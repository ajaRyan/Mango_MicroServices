extern alias AuthApi;

using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Ocelot.Configuration;
using Ocelot.Requester;
using AuthDbContext = AuthApi::Mango.Service.CouponAPI.Data.ApplicationDbContext;
using CouponDbContext = Mango.Service.CouponAPI.Data.ApplicationDbContext;
using ProductDbContext = Mango.Service.ProductApi.Data.ApplicationDbContext;
using CartDbContext = Mango.Service.ShoppingCartApi.Data.ApplicationDbContext;
using OrderDbContext = Mango.Service.OrderApi.Data.ApplicationDbContext;

namespace Mango.IntegrationTests;

/// <summary>
/// Spins up isolated in-memory TestServer instances for Gateway and all 5 microservices,
/// wiring Ocelot and inter-service HttpClient calls in-memory using SQLite databases.
/// </summary>
public sealed class MangoTestCluster : IAsyncLifetime
{
    public const string TestJwtSecret = "TestOnly_Mango_JWT_Signing_Key_For_Integration_Suite_AtLeast_32Bytes!";
    public const string TestInternalApiKey = "TestOnly_Mango_Internal_Api_Key_For_Integration_Suite_AtLeast_32Bytes!";
    public const string TestIssuer = "Mango-auth-API";
    public const string TestAudience = "Mango-Client";

    public ConcurrentQueue<(string Hop, string? CorrelationId)> CorrelationHops { get; } = new();
    private readonly List<SqliteConnection> _sqliteConnections = [];

    public WebApplicationFactory<AuthApi::Mango.Service.AuthApi.AuthApiEntryPoint> AuthFactory { get; private set; } = null!;
    public WebApplicationFactory<Mango.Service.CouponAPI.CouponApiEntryPoint> CouponFactory { get; private set; } = null!;
    public WebApplicationFactory<Mango.Service.ProductApi.ProductApiEntryPoint> ProductFactory { get; private set; } = null!;
    public WebApplicationFactory<Mango.Service.ShoppingCartApi.ShoppingCartApiEntryPoint> CartFactory { get; private set; } = null!;
    public WebApplicationFactory<Mango.Service.OrderApi.OrderApiEntryPoint> OrderFactory { get; private set; } = null!;
    public WebApplicationFactory<Mango.GateAwaySolution.GatewayEntryPoint> GatewayFactory { get; private set; } = null!;
    public WebApplicationFactory<Mango.Web.WebEntryPoint> WebFactory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        AuthFactory = CreateDbServiceFactory<AuthApi::Mango.Service.AuthApi.AuthApiEntryPoint, AuthDbContext>(
            new Dictionary<string, string?>
            {
                ["ApiSetting:JwtOptions:Secret"] = TestJwtSecret,
                ["ApiSetting:JwtOptions:Issuer"] = TestIssuer,
                ["ApiSetting:JwtOptions:Audience"] = TestAudience,
                ["InternalApi:Key"] = TestInternalApiKey
            });

        ProductFactory = CreateDbServiceFactory<Mango.Service.ProductApi.ProductApiEntryPoint, ProductDbContext>(
            JwtSettings());

        CouponFactory = CreateDbServiceFactory<Mango.Service.CouponAPI.CouponApiEntryPoint, CouponDbContext>(
            new Dictionary<string, string?>(JwtSettings())
            {
                ["Stripe:SecretKey"] = ""
            });

        CartFactory = CreateDbServiceFactory<Mango.Service.ShoppingCartApi.ShoppingCartApiEntryPoint, CartDbContext>(
            new Dictionary<string, string?>(JwtSettings())
            {
                ["ServiceUrls:ProductAPI"] = "http://localhost:7000",
                ["ServiceUrls:CouponAPI"] = "http://localhost:7001"
            },
            services =>
            {
                services.AddHttpClient("ProductAPI")
                    .ConfigurePrimaryHttpMessageHandler(() => new TraceRecordingHandler(
                        "CartApi->ProductApi", CorrelationHops, ProductFactory.Server.CreateHandler()));
                services.AddHttpClient("CouponAPI")
                    .ConfigurePrimaryHttpMessageHandler(() => new TraceRecordingHandler(
                        "CartApi->CouponApi", CorrelationHops, CouponFactory.Server.CreateHandler()));
            });

        OrderFactory = CreateDbServiceFactory<Mango.Service.OrderApi.OrderApiEntryPoint, OrderDbContext>(
            new Dictionary<string, string?>(JwtSettings())
            {
                ["ServiceUrls:ProductAPI"] = "http://localhost:7000",
                ["ServiceUrls:CouponAPI"] = "http://localhost:7001",
                ["ServiceUrls:ShoppingCartAPI"] = "http://localhost:7003",
                ["Stripe:SecretKey"] = ""
            },
            services =>
            {
                services.AddHttpClient("ProductAPI")
                    .ConfigurePrimaryHttpMessageHandler(() => ProductFactory.Server.CreateHandler());
                services.AddHttpClient("CouponAPI")
                    .ConfigurePrimaryHttpMessageHandler(() => CouponFactory.Server.CreateHandler());
                services.AddHttpClient("ShoppingCartAPI")
                    .ConfigurePrimaryHttpMessageHandler(() => CartFactory.Server.CreateHandler());
            });

        // Start downstream test servers before Gateway routes into them
        EnsureServersStarted();

        GatewayFactory = new WebApplicationFactory<Mango.GateAwaySolution.GatewayEntryPoint>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                foreach (var kv in JwtSettings())
                {
                    builder.UseSetting(kv.Key, kv.Value);
                }
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(JwtSettings());
                });
                builder.ConfigureServices(services =>
                {
                    var handlerMap = new DownstreamHandlerMap(new Dictionary<int, Func<HttpMessageHandler>>
                    {
                        [7000] = () => ProductFactory.Server.CreateHandler(),
                        [7001] = () => CouponFactory.Server.CreateHandler(),
                        [7002] = () => AuthFactory.Server.CreateHandler(),
                        [7003] = () => CartFactory.Server.CreateHandler(),
                        [7004] = () => OrderFactory.Server.CreateHandler()
                    });
                    services.AddSingleton(handlerMap);
                    services.AddSingleton(CorrelationHops);
                    services.RemoveAll<IMessageInvokerPool>();
                    services.AddSingleton<IMessageInvokerPool, InMemoryMessageInvokerPool>();
                    services.AddHttpClient("SwaggerDownstream")
                        .ConfigurePrimaryHttpMessageHandler(() => new PortRoutingTestHandler(handlerMap));
                });
            });

        WebFactory = new WebApplicationFactory<Mango.Web.WebEntryPoint>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                var webSettings = new Dictionary<string, string?>
                {
                    ["ServiceUrl:AuthApi"] = "http://localhost:7002",
                    ["ServiceUrl:CouponApi"] = "http://localhost:7777",
                    ["ServiceUrl:ProductApi"] = "http://localhost:7777",
                    ["ServiceUrl:ShoppingCartApi"] = "http://localhost:7777",
                    ["ServiceUrl:OrderApi"] = "http://localhost:7777",
                    ["InternalApi:Key"] = TestInternalApiKey
                };
                foreach (var kv in webSettings)
                {
                    builder.UseSetting(kv.Key, kv.Value);
                }
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(webSettings);
                });
            });

        await EnsureDatabaseCreatedAsync<AuthDbContext>(AuthFactory.Services);
        await EnsureDatabaseCreatedAsync<ProductDbContext>(ProductFactory.Services);
        await EnsureDatabaseCreatedAsync<CouponDbContext>(CouponFactory.Services);
        await EnsureDatabaseCreatedAsync<CartDbContext>(CartFactory.Services);
        await EnsureDatabaseCreatedAsync<OrderDbContext>(OrderFactory.Services);
    }

    private void EnsureServersStarted()
    {
        _ = AuthFactory.CreateClient();
        _ = ProductFactory.CreateClient();
        _ = CouponFactory.CreateClient();
        _ = CartFactory.CreateClient();
        _ = OrderFactory.CreateClient();
    }

    private WebApplicationFactory<TEntry> CreateDbServiceFactory<TEntry, TDbContext>(
        IDictionary<string, string?> settings,
        Action<IServiceCollection>? extraServices = null)
        where TEntry : class
        where TDbContext : DbContext
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        _sqliteConnections.Add(conn);

        return new WebApplicationFactory<TEntry>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                foreach (var kv in settings)
                {
                    builder.UseSetting(kv.Key, kv.Value);
                }
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(settings);
                });
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IDbContextOptionsConfiguration<TDbContext>>();
                    services.RemoveAll<DbContextOptions<TDbContext>>();
                    services.RemoveAll<TDbContext>();
                    services.AddDbContext<TDbContext>(options => options.UseSqlite(conn));
                    extraServices?.Invoke(services);
                });
            });
    }

    private static async Task EnsureDatabaseCreatedAsync<TDbContext>(IServiceProvider rootServices)
        where TDbContext : DbContext
    {
        using var scope = rootServices.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TDbContext>();
        await db.Database.EnsureCreatedAsync();
    }

    private static Dictionary<string, string?> JwtSettings() => new()
    {
        ["ApiSetting:Secret"] = TestJwtSecret,
        ["ApiSetting:Issuer"] = TestIssuer,
        ["ApiSetting:Audience"] = TestAudience
    };

    public async Task DisposeAsync()
    {
        if (WebFactory != null) await WebFactory.DisposeAsync();
        if (GatewayFactory != null) await GatewayFactory.DisposeAsync();
        if (OrderFactory != null) await OrderFactory.DisposeAsync();
        if (CartFactory != null) await CartFactory.DisposeAsync();
        if (CouponFactory != null) await CouponFactory.DisposeAsync();
        if (ProductFactory != null) await ProductFactory.DisposeAsync();
        if (AuthFactory != null) await AuthFactory.DisposeAsync();
        foreach (var conn in _sqliteConnections)
        {
            await conn.DisposeAsync();
        }
    }

    internal sealed class DownstreamHandlerMap(IReadOnlyDictionary<int, Func<HttpMessageHandler>> handlers)
    {
        public Func<HttpMessageHandler>? Resolve(int port) =>
            handlers.TryGetValue(port, out var factory) ? factory : null;
    }

    private sealed class InMemoryMessageInvokerPool(
        DownstreamHandlerMap map,
        ConcurrentQueue<(string Hop, string? CorrelationId)>? hops = null) : IMessageInvokerPool
    {
        public HttpMessageInvoker Get(DownstreamRoute downstreamRoute)
        {
            var port = downstreamRoute.DownstreamAddresses.FirstOrDefault()?.Port ?? -1;
            var handlerFactory = map.Resolve(port)
                ?? throw new InvalidOperationException($"No in-memory server registered for downstream port {port}.");

            return new HttpMessageInvoker(
                new TraceRecordingHandler($"Gateway->Port{port}", hops, handlerFactory(), rewriteHttpsToHttp: true),
                disposeHandler: true);
        }

        public void Clear() { }
    }

    private sealed class PortRoutingTestHandler(DownstreamHandlerMap map) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var port = request.RequestUri?.Port ?? -1;
            var factory = map.Resolve(port)
                ?? throw new InvalidOperationException($"No in-memory server registered for Swagger downstream port {port}.");

            if (request.RequestUri is not null && request.RequestUri.Scheme == "https")
            {
                var ub = new UriBuilder(request.RequestUri) { Scheme = "http" };
                request.RequestUri = ub.Uri;
            }

            using var invoker = new HttpMessageInvoker(factory(), disposeHandler: true);
            return invoker.SendAsync(request, cancellationToken);
        }
    }

    private sealed class TraceRecordingHandler : DelegatingHandler
    {
        private readonly string _hop;
        private readonly ConcurrentQueue<(string Hop, string? CorrelationId)>? _hops;
        private readonly bool _rewriteHttpsToHttp;

        public TraceRecordingHandler(
            string hop,
            ConcurrentQueue<(string Hop, string? CorrelationId)>? hops,
            HttpMessageHandler innerHandler,
            bool rewriteHttpsToHttp = false)
            : base(innerHandler)
        {
            _hop = hop;
            _hops = hops;
            _rewriteHttpsToHttp = rewriteHttpsToHttp;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_rewriteHttpsToHttp &&
                request.RequestUri != null &&
                string.Equals(request.RequestUri.Scheme, "https", StringComparison.OrdinalIgnoreCase))
            {
                var uriBuilder = new UriBuilder(request.RequestUri) { Scheme = "http" };
                request.RequestUri = uriBuilder.Uri;
            }

            if (_hops != null)
            {
                var corr = request.Headers.TryGetValues("X-Correlation-Id", out var vals)
                    ? vals.FirstOrDefault()
                    : null;
                _hops.Enqueue((_hop, corr));
            }

            return base.SendAsync(request, cancellationToken);
        }
    }
}
