using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Mango.GateAwaySolution.Services;

/// <summary>
/// Aggregates OpenAPI 3.x documents from all internal backend microservices into a single
/// unified Gateway specification, rewriting paths to Ocelot upstream routes, prefixing
/// schemas to avoid cross-service collisions, and excluding any unrouted internal endpoints.
/// </summary>
public sealed partial class GatewaySwaggerAggregator(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<GatewaySwaggerAggregator> logger)
{
    private sealed record DownstreamServiceSpec(string Name, string BaseUrl, List<OcelotRouteRule> Routes);
    private sealed record OcelotRouteRule(
        string UpstreamPath,
        string DownstreamPath,
        HashSet<string> Methods,
        bool RequiresAuth);

    private readonly SemaphoreSlim _cacheLock = new(1, 1);
    private string? _cachedSpecJson;
    private DateTimeOffset _cacheExpiresAt = DateTimeOffset.MinValue;
    private static readonly TimeSpan SpecCacheDuration = TimeSpan.FromMinutes(5);

    public async Task<string> BuildUnifiedOpenApiJsonAsync(CancellationToken cancellationToken = default)
    {
        if (_cachedSpecJson is not null && DateTimeOffset.UtcNow < _cacheExpiresAt)
        {
            return _cachedSpecJson;
        }

        await _cacheLock.WaitAsync(cancellationToken);
        try
        {
            if (_cachedSpecJson is not null && DateTimeOffset.UtcNow < _cacheExpiresAt)
            {
                return _cachedSpecJson;
            }

            var (json, allSucceeded) = await BuildUnifiedOpenApiJsonCoreAsync(cancellationToken);
            if (allSucceeded)
            {
                _cachedSpecJson = json;
                _cacheExpiresAt = DateTimeOffset.UtcNow.Add(SpecCacheDuration);
            }
            return json;
        }
        finally
        {
            _cacheLock.Release();
        }
    }

    private async Task<(string Json, bool AllSucceeded)> BuildUnifiedOpenApiJsonCoreAsync(CancellationToken cancellationToken)
    {
        var services = DiscoverServicesFromOcelot();
        var mergedPaths = new JsonObject();
        var mergedSchemas = new JsonObject();
        var mergedTags = new JsonArray();

        var fetchTasks = services.Select(async svc =>
        {
            var doc = await FetchDownstreamSwaggerAsync(svc, cancellationToken);
            return (Service: svc, Document: doc);
        }).ToArray();

        var results = await Task.WhenAll(fetchTasks);

        foreach (var (service, doc) in results)
        {
            mergedTags.Add(new JsonObject
            {
                ["name"] = service.Name,
                ["description"] = $"{service.Name} microservice endpoints routed via Gateway"
            });

            if (doc is null)
            {
                continue;
            }

            // 1. Copy & prefix schemas so identical DTO names (e.g. ResponsesDto, ProductDto) never collide
            var schemaPrefix = $"{service.Name}_";
            if (doc["components"]?["schemas"] is JsonObject schemas)
            {
                foreach (var kv in schemas)
                {
                    if (kv.Value is null) continue;
                    var clonedSchema = kv.Value.DeepClone();
                    RewriteSchemaRefs(clonedSchema, schemaPrefix);
                    mergedSchemas[schemaPrefix + kv.Key] = clonedSchema;
                }
            }

            // 2. Include ONLY paths/methods explicitly exposed by Ocelot routes
            if (doc["paths"] is not JsonObject downstreamPaths)
            {
                continue;
            }

            foreach (var route in service.Routes)
            {
                var downstreamPathOnly = route.DownstreamPath.Split('?')[0];
                var matchingEntry = FindMatchingDownstreamPath(downstreamPaths, downstreamPathOnly);
                if (matchingEntry is null)
                {
                    continue;
                }

                var (matchedDownstreamKey, pathItemNode) = matchingEntry.Value;
                if (pathItemNode is not JsonObject pathItem)
                {
                    continue;
                }

                if (mergedPaths[route.UpstreamPath] is not JsonObject upstreamPathItem)
                {
                    upstreamPathItem = new JsonObject();
                    mergedPaths[route.UpstreamPath] = upstreamPathItem;
                }

                foreach (var method in route.Methods)
                {
                    var lowerMethod = method.ToLowerInvariant();
                    if (pathItem[lowerMethod] is not JsonObject operationNode)
                    {
                        continue;
                    }

                    var clonedOp = operationNode.DeepClone().AsObject();
                    RewriteSchemaRefs(clonedOp, schemaPrefix);
                    clonedOp["tags"] = new JsonArray(service.Name);

                    if (route.RequiresAuth)
                    {
                        clonedOp["security"] = new JsonArray(
                            new JsonObject { ["Bearer"] = new JsonArray() });
                    }
                    else
                    {
                        clonedOp.Remove("security");
                    }

                    AlignPathParameters(clonedOp, matchedDownstreamKey, route.UpstreamPath);
                    upstreamPathItem[lowerMethod] = clonedOp;
                }
            }
        }

        var unifiedDoc = new JsonObject
        {
            ["openapi"] = "3.0.4",
            ["info"] = new JsonObject
            {
                ["title"] = "Mango MicroServices — Unified API Gateway",
                ["version"] = "v1",
                ["description"] = "Combined API documentation for Auth, Product, Coupon, ShoppingCart, and Order services. All 'Try it out' requests execute through this Gateway."
            },
            ["servers"] = new JsonArray(
                new JsonObject { ["url"] = "/", ["description"] = "Current Gateway Origin" }),
            ["tags"] = mergedTags,
            ["paths"] = mergedPaths,
            ["components"] = new JsonObject
            {
                ["schemas"] = mergedSchemas,
                ["securitySchemes"] = new JsonObject
                {
                    ["Bearer"] = new JsonObject
                    {
                        ["type"] = "http",
                        ["scheme"] = "bearer",
                        ["bearerFormat"] = "JWT",
                        ["description"] = "Enter the JWT token returned by POST /api/auth/login"
                    }
                }
            }
        };

        var allSucceeded = results.Length > 0 && results.All(r => r.Document is not null);
        return (unifiedDoc.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), allSucceeded);
    }

    private async Task<JsonObject?> FetchDownstreamSwaggerAsync(
        DownstreamServiceSpec service,
        CancellationToken cancellationToken)
    {
        try
        {
            var client = httpClientFactory.CreateClient("SwaggerDownstream");
            var swaggerUrl = $"{service.BaseUrl.TrimEnd('/')}/swagger/v1/swagger.json";
            using var response = await client.GetAsync(swaggerUrl, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Swagger fetch for {Service} ({Url}) returned HTTP {StatusCode}.",
                    service.Name, swaggerUrl, (int)response.StatusCode);
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            return JsonNode.Parse(json) as JsonObject;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to fetch Swagger spec for {Service} from {BaseUrl}.", service.Name, service.BaseUrl);
            return null;
        }
    }

    private List<DownstreamServiceSpec> DiscoverServicesFromOcelot()
    {
        var grouped = new Dictionary<string, DownstreamServiceSpec>(StringComparer.OrdinalIgnoreCase);

        foreach (var route in configuration.GetSection("Routes").GetChildren())
        {
            var upstream = route["UpstreamPathTemplate"];
            var downstream = route["DownstreamPathTemplate"];
            var scheme = route["DownstreamScheme"] ?? "https";
            var host = route["DownstreamHostAndPorts:0:Host"];
            var port = route.GetValue<int?>("DownstreamHostAndPorts:0:Port");
            var methods = route.GetSection("UpstreamHttpMethod").Get<string[]>() ?? [];
            var requiresAuth = !string.IsNullOrWhiteSpace(route["AuthenticationOptions:AuthenticationProviderKey"]);

            if (string.IsNullOrWhiteSpace(upstream) ||
                string.IsNullOrWhiteSpace(downstream) ||
                string.IsNullOrWhiteSpace(host))
            {
                continue;
            }

            var serviceName = ResolveServiceName(upstream);
            var isDefaultPort = (scheme.Equals("https", StringComparison.OrdinalIgnoreCase) && port == 443) ||
                                (scheme.Equals("http", StringComparison.OrdinalIgnoreCase) && port == 80) ||
                                port is null;
            var baseUrl = isDefaultPort ? $"{scheme}://{host}" : $"{scheme}://{host}:{port}";

            if (!grouped.TryGetValue(serviceName, out var spec))
            {
                spec = new DownstreamServiceSpec(serviceName, baseUrl, []);
                grouped[serviceName] = spec;
            }

            spec.Routes.Add(new OcelotRouteRule(
                upstream,
                downstream,
                new HashSet<string>(methods, StringComparer.OrdinalIgnoreCase),
                requiresAuth));
        }

        var preferredOrder = new[] { "Auth", "Product", "Coupon", "ShoppingCart", "Order" };
        return grouped.Values
            .OrderBy(s =>
            {
                var idx = Array.IndexOf(preferredOrder, s.Name);
                return idx >= 0 ? idx : int.MaxValue;
            })
            .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string ResolveServiceName(string upstreamPath)
    {
        if (upstreamPath.StartsWith("/api/auth", StringComparison.OrdinalIgnoreCase)) return "Auth";
        if (upstreamPath.StartsWith("/api/product", StringComparison.OrdinalIgnoreCase)) return "Product";
        if (upstreamPath.StartsWith("/api/coupon", StringComparison.OrdinalIgnoreCase)) return "Coupon";
        if (upstreamPath.StartsWith("/api/cart", StringComparison.OrdinalIgnoreCase)) return "ShoppingCart";
        if (upstreamPath.StartsWith("/api/order", StringComparison.OrdinalIgnoreCase)) return "Order";
        return "Other";
    }

    private static (string Key, JsonNode? Value)? FindMatchingDownstreamPath(
        JsonObject downstreamPaths,
        string targetPath)
    {
        var normalizedTarget = NormalizeTemplate(targetPath);
        foreach (var kv in downstreamPaths)
        {
            if (string.Equals(NormalizeTemplate(kv.Key), normalizedTarget, StringComparison.OrdinalIgnoreCase))
            {
                return (kv.Key, kv.Value);
            }
        }
        return null;
    }

    private static string NormalizeTemplate(string path) =>
        TemplateParamRegex().Replace(path.TrimEnd('/'), "{}");

    private static void AlignPathParameters(JsonObject operation, string downstreamTemplate, string upstreamTemplate)
    {
        var upstreamParams = TemplateParamRegex().Matches(upstreamTemplate).Select(m => m.Groups[1].Value).ToList();
        var downstreamParams = TemplateParamRegex().Matches(downstreamTemplate).Select(m => m.Groups[1].Value).ToList();

        var parameters = operation["parameters"] as JsonArray;
        if (parameters is null && upstreamParams.Count == 0)
        {
            return;
        }

        parameters ??= new JsonArray();
        operation["parameters"] = parameters;

        // Rename matching positional path parameters (e.g. {code} -> {couponCode})
        for (var i = 0; i < Math.Min(downstreamParams.Count, upstreamParams.Count); i++)
        {
            var oldName = downstreamParams[i];
            var newName = upstreamParams[i];
            if (string.Equals(oldName, newName, StringComparison.Ordinal)) continue;

            foreach (var pNode in parameters)
            {
                if (pNode is JsonObject pObj &&
                    string.Equals(pObj["in"]?.GetValue<string>(), "path", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(pObj["name"]?.GetValue<string>(), oldName, StringComparison.OrdinalIgnoreCase))
                {
                    pObj["name"] = newName;
                }
            }
        }

        // Convert query params promoted to path params by Ocelot (e.g. /api/order/GetOrders/{userId})
        foreach (var upParam in upstreamParams)
        {
            JsonObject? existing = null;
            foreach (var pNode in parameters)
            {
                if (pNode is JsonObject pObj &&
                    string.Equals(pObj["name"]?.GetValue<string>(), upParam, StringComparison.OrdinalIgnoreCase))
                {
                    existing = pObj;
                    break;
                }
            }

            if (existing is not null)
            {
                existing["name"] = upParam;
                existing["in"] = "path";
                existing["required"] = true;
            }
            else
            {
                parameters.Add(new JsonObject
                {
                    ["name"] = upParam,
                    ["in"] = "path",
                    ["required"] = true,
                    ["schema"] = new JsonObject { ["type"] = "string" }
                });
            }
        }
    }

    private static void RewriteSchemaRefs(JsonNode? node, string schemaPrefix)
    {
        if (node is JsonObject obj)
        {
            if (obj["$ref"] is JsonValue refVal && refVal.TryGetValue<string>(out var refStr))
            {
                const string prefix = "#/components/schemas/";
                if (refStr.StartsWith(prefix, StringComparison.Ordinal))
                {
                    var schemaName = refStr[prefix.Length..];
                    if (!schemaName.StartsWith(schemaPrefix, StringComparison.Ordinal))
                    {
                        obj["$ref"] = prefix + schemaPrefix + schemaName;
                    }
                }
            }

            foreach (var kv in obj)
            {
                RewriteSchemaRefs(kv.Value, schemaPrefix);
            }
        }
        else if (node is JsonArray arr)
        {
            foreach (var item in arr)
            {
                RewriteSchemaRefs(item, schemaPrefix);
            }
        }
    }

    [GeneratedRegex(@"\{([^}]+)\}")]
    private static partial Regex TemplateParamRegex();
}

