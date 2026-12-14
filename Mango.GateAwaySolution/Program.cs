using Mango.GateAwaySolution.Extention;
using Mango.GateAwaySolution.Middleware;
using Mango.GateAwaySolution.Services;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Ocelot.DependencyInjection;
using Ocelot.Middleware;
using System.Text.Json;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.AddAuthentication();

builder.Configuration.AddJsonFile("ocelot.json", optional: false, reloadOnChange: true);
ApplyDownstreamServiceOverrides(builder.Configuration);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var authPermitLimit = builder.Configuration.GetValue<int?>("RateLimiting:AuthPermitLimit")
    ?? (builder.Environment.IsEnvironment("Testing") ? 1000 : 10);
var authWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:AuthWindowSeconds") ?? 60;

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.ContentType = "application/json";
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
        }
        await context.HttpContext.Response.WriteAsync(
            JsonSerializer.Serialize(new { isSuccess = false, message = "Too many authentication requests. Please try again later." }),
            token);
    };
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
    {
        var path = httpContext.Request.Path.Value ?? string.Empty;
        var isAuthEndpoint =
            path.Equals("/api/auth/login", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("/api/auth/register", StringComparison.OrdinalIgnoreCase);

        if (!isAuthEndpoint)
        {
            return RateLimitPartition.GetNoLimiter("non-auth");
        }

        var clientIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter($"auth:{clientIp}", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = authPermitLimit,
            Window = TimeSpan.FromSeconds(authWindowSeconds),
            QueueLimit = 0,
            AutoReplenishment = true
        });
    });
});

builder.Services.AddTransient<ColdStartRetryDelegatingHandler>();
builder.Services.AddHttpClient("SwaggerDownstream", client =>
    {
        client.Timeout = TimeSpan.FromSeconds(60);
    })
    .AddHttpMessageHandler<ColdStartRetryDelegatingHandler>();
builder.Services.AddSingleton<GatewaySwaggerAggregator>();

builder.Services.AddHealthChecks();
builder.Services.AddOcelot(builder.Configuration)
    .AddDelegatingHandler<ColdStartRetryDelegatingHandler>(true);

var app = builder.Build();

app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseRateLimiter();

app.UseHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json";
        var payload = new
        {
            status = report.Status.ToString(),
            service = "Mango.GateAwaySolution",
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
            checks = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString(),
                description = e.Value.Description
            })
        };
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }
});

app.MapWhen(
    ctx => ctx.Request.Path == "/",
    branch => branch.Run(async ctx =>
    {
        ctx.Response.ContentType = "application/json";
        await ctx.Response.WriteAsync(JsonSerializer.Serialize(new
        {
            service = "Mango.GateAwaySolution",
            status = "Running",
            health = "/health",
            swagger = "/swagger"
        }));
    }));

app.MapWhen(
    ctx => ctx.Request.Path.Equals("/swagger/v1/swagger.json", StringComparison.OrdinalIgnoreCase),
    branch => branch.Run(async ctx =>
    {
        var aggregator = ctx.RequestServices.GetRequiredService<GatewaySwaggerAggregator>();
        var json = await aggregator.BuildUnifiedOpenApiJsonAsync(ctx.RequestAborted);
        ctx.Response.ContentType = "application/json";
        await ctx.Response.WriteAsync(json, ctx.RequestAborted);
    }));

app.MapWhen(
    ctx => ctx.Request.Path.StartsWithSegments("/swagger", StringComparison.OrdinalIgnoreCase),
    branch => branch.UseSwaggerUI(options =>
    {
        options.RoutePrefix = "swagger";
        options.DocumentTitle = "Mango MicroServices — Unified API Gateway";
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Mango Unified API v1");
        options.EnablePersistAuthorization();
    }));

await app.UseOcelot();
await app.RunAsync();

static void ApplyDownstreamServiceOverrides(IConfigurationBuilder configBuilder)
{
    var tempConfig = configBuilder.Build();
    var portToServiceKey = new Dictionary<int, string>
    {
        [7000] = "DownstreamServices:ProductApi",
        [7001] = "DownstreamServices:CouponApi",
        [7002] = "DownstreamServices:AuthApi",
        [7003] = "DownstreamServices:ShoppingCartApi",
        [7004] = "DownstreamServices:OrderApi"
    };

    var overrides = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

    var publicBaseUrl = tempConfig["Gateway:PublicBaseUrl"];
    if (!string.IsNullOrWhiteSpace(publicBaseUrl))
    {
        overrides["GlobalConfiguration:BaseUrl"] = publicBaseUrl.TrimEnd('/');
    }

    var routesSection = tempConfig.GetSection("Routes");
    foreach (var route in routesSection.GetChildren())
    {
        var portValue = route.GetValue<int?>("DownstreamHostAndPorts:0:Port");
        if (portValue is null || !portToServiceKey.TryGetValue(portValue.Value, out var serviceKey))
        {
            continue;
        }

        var targetUrl = tempConfig[serviceKey];
        if (string.IsNullOrWhiteSpace(targetUrl) || !Uri.TryCreate(targetUrl.Trim(), UriKind.Absolute, out var uri))
        {
            continue;
        }

        var routePrefix = $"Routes:{route.Key}";
        overrides[$"{routePrefix}:DownstreamScheme"] = uri.Scheme;
        overrides[$"{routePrefix}:DownstreamHostAndPorts:0:Host"] = uri.Host;
        overrides[$"{routePrefix}:DownstreamHostAndPorts:0:Port"] = uri.Port.ToString();
    }

    if (overrides.Count > 0)
    {
        configBuilder.AddInMemoryCollection(overrides);
    }
}

namespace Mango.GateAwaySolution
{
    public sealed class GatewayEntryPoint { }
}
