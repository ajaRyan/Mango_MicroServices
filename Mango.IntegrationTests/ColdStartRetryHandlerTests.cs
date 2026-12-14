extern alias AuthApi;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using AuthUser = AuthApi::Mango.Service.AuthApi.Models.ApplicationUser;
using AuthBootstrapper = AuthApi::Mango.Service.AuthApi.Services.AdminBootstrapper;

namespace Mango.IntegrationTests;

public sealed class ColdStartRetryHandlerTests : IClassFixture<MangoTestCluster>
{
    private readonly MangoTestCluster _cluster;

    public ColdStartRetryHandlerTests(MangoTestCluster cluster)
    {
        _cluster = cluster;
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task AllHandlers_MutatingMethods_NeverRetryOnTransient503(string methodName)
    {
        var method = new HttpMethod(methodName);
        foreach (var (name, handler) in CreateAllProductionHandlers())
        {
            var stub = new SequenceHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            handler.InnerHandler = stub;

            using var client = new HttpClient(handler);
            using var req = new HttpRequestMessage(method, "https://example.test/api/order/CreateOrder")
            {
                Content = method == HttpMethod.Delete ? null : JsonContent.Create(new { id = 1 })
            };

            var response = await client.SendAsync(req);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal(1, stub.CallCount);
            Assert.False(string.IsNullOrEmpty(name));
        }
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task AllHandlers_MutatingMethods_NeverRetryOnHttpRequestException(string methodName)
    {
        var method = new HttpMethod(methodName);
        foreach (var (_, handler) in CreateAllProductionHandlers())
        {
            var stub = new SequenceHandler(_ => throw new HttpRequestException("Simulated cold-start reset"));
            handler.InnerHandler = stub;

            using var client = new HttpClient(handler);
            using var req = new HttpRequestMessage(method, "https://example.test/api/order/CreateOrder");

            await Assert.ThrowsAsync<HttpRequestException>(() => client.SendAsync(req));
            Assert.Equal(1, stub.CallCount);
        }
    }

    [Fact]
    public async Task AllHandlers_GetMethod_RetriesTransient502And503UntilSuccess()
    {
        foreach (var (_, handler) in CreateAllProductionHandlers())
        {
            var stub = new SequenceHandler(attempt => attempt switch
            {
                1 => new HttpResponseMessage(HttpStatusCode.BadGateway),
                2 => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
                _ => new HttpResponseMessage(HttpStatusCode.OK)
            });
            handler.InnerHandler = stub;

            using var client = new HttpClient(handler);
            var response = await client.GetAsync("https://example.test/api/product");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(3, stub.CallCount);
        }
    }

    [Fact]
    public async Task AllHandlers_GetMethod_DoesNotRetryNonTransientErrors()
    {
        foreach (var (_, handler) in CreateAllProductionHandlers())
        {
            var stub = new SequenceHandler(_ => new HttpResponseMessage(HttpStatusCode.BadRequest));
            handler.InnerHandler = stub;

            using var client = new HttpClient(handler);
            var response = await client.GetAsync("https://example.test/api/product/999");

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(1, stub.CallCount);
        }
    }

    [Fact]
    public async Task AdminBootstrapper_CreatesFirstAdminFromEnvVars_AndIsIdempotent()
    {
        var bootstrapEmail = $"prod-admin-{Guid.NewGuid():N}@mango.test";
        var bootstrapPassword = "ProdAdmin#2026!Strong";
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AdminBootstrap:Email"] = bootstrapEmail,
                ["AdminBootstrap:Password"] = bootstrapPassword,
                ["AdminBootstrap:Name"] = "Production Admin"
            })
            .Build();

        using (var scope = _cluster.AuthFactory.Services.CreateScope())
        {
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AuthUser>>();

            // Run twice to verify idempotency
            await AuthBootstrapper.BootstrapAsync(roleManager, userManager, config, NullLogger.Instance);
            await AuthBootstrapper.BootstrapAsync(roleManager, userManager, config, NullLogger.Instance);

            var user = await userManager.FindByEmailAsync(bootstrapEmail);
            Assert.NotNull(user);
            Assert.True(await userManager.IsInRoleAsync(user!, "ADMIN"));
        }

        // Verify the bootstrapped admin can log in and receive a JWT token
        using var authClient = _cluster.AuthFactory.CreateClient();
        var loginResp = await authClient.PostAsJsonAsync("/api/auth/login", new
        {
            username = bootstrapEmail,
            password = bootstrapPassword
        });
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

        using var doc = JsonDocument.Parse(await loginResp.Content.ReadAsStringAsync());
        Assert.True(doc.RootElement.GetProperty("isSuccess").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("result").GetProperty("token").GetString()));
    }

    private static (string Name, DelegatingHandler Handler)[] CreateAllProductionHandlers()
    {
        var prodEnv = new FakeHostEnvironment("Production");
        var zeroDelays = new[] { TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero };

        return
        [
            ("Web", new Mango.Web.Utility.ColdStartRetryDelegatingHandler(
                prodEnv, NullLogger<Mango.Web.Utility.ColdStartRetryDelegatingHandler>.Instance, zeroDelays)),
            ("Gateway", new Mango.GateAwaySolution.Middleware.ColdStartRetryDelegatingHandler(
                prodEnv, NullLogger<Mango.GateAwaySolution.Middleware.ColdStartRetryDelegatingHandler>.Instance, zeroDelays)),
            ("OrderApi", new Mango.Service.OrderApi.Utility.ColdStartRetryDelegatingHandler(
                prodEnv, NullLogger<Mango.Service.OrderApi.Utility.ColdStartRetryDelegatingHandler>.Instance, zeroDelays)),
            ("ShoppingCartApi", new Mango.Service.ShoppingCartApi.Utility.ColdStartRetryDelegatingHandler(
                prodEnv, NullLogger<Mango.Service.ShoppingCartApi.Utility.ColdStartRetryDelegatingHandler>.Instance, zeroDelays))
        ];
    }

    private sealed class SequenceHandler(Func<int, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public int CallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(responder(CallCount));
        }
    }

    private sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "TestApp";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
