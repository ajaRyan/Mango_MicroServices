using Mango.GateAwaySolution.Extention;
using Mango.GateAwaySolution.Middleware;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Ocelot.DependencyInjection;
using Ocelot.Middleware;
using System.Text.Json;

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
builder.Services.AddHealthChecks();
builder.Services.AddOcelot(builder.Configuration)
    .AddDelegatingHandler<ColdStartRetryDelegatingHandler>(true);

var app = builder.Build();

app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();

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
            health = "/health"
        }));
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
        [7003] = "DownstreamServices:ShoppingCartApi",
        [7004] = "DownstreamServices:OrderApi"
    };

    var overrides = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

    var publicBaseUrl = NormalizeServiceUrl(tempConfig["Gateway:PublicBaseUrl"]);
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

        var targetUrl = NormalizeServiceUrl(tempConfig[serviceKey]);
        if (string.IsNullOrWhiteSpace(targetUrl) || !Uri.TryCreate(targetUrl, UriKind.Absolute, out var uri))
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

static string? NormalizeServiceUrl(string? raw)
{
    if (string.IsNullOrWhiteSpace(raw))
    {
        return null;
    }
    var trimmed = raw.Trim().TrimEnd('/');
    return trimmed.Contains("://", StringComparison.Ordinal) ? trimmed : $"https://{trimmed}";
}

namespace Mango.GateAwaySolution
{
    public sealed class GatewayEntryPoint { }
}
