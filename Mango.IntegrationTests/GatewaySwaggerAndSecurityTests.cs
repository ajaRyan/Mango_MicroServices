using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace Mango.IntegrationTests;

public sealed class GatewaySwaggerAndSecurityTests : IClassFixture<MangoTestCluster>
{
    private readonly MangoTestCluster _cluster;

    public GatewaySwaggerAndSecurityTests(MangoTestCluster cluster)
    {
        _cluster = cluster;
    }

    [Fact]
    public async Task Gateway_UnifiedSwaggerUI_And_OpenApiJson_CombineAll5Apis_AndHideInternalAuthRoutes()
    {
        using var gateway = _cluster.GatewayFactory.CreateClient();

        // 1. Swagger UI HTML loads at /swagger/index.html
        var uiResp = await gateway.GetAsync("/swagger/index.html");
        Assert.Equal(HttpStatusCode.OK, uiResp.StatusCode);
        var uiHtml = await uiResp.Content.ReadAsStringAsync();
        Assert.Contains("Mango MicroServices", uiHtml, StringComparison.OrdinalIgnoreCase);

        // 2. Unified OpenAPI JSON loads at /swagger/v1/swagger.json
        var specResp = await gateway.GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, specResp.StatusCode);
        using var doc = JsonDocument.Parse(await specResp.Content.ReadAsStringAsync());

        // Servers points to Gateway origin ("/") so "Try it out" always goes through Gateway
        var serverUrl = doc.RootElement.GetProperty("servers")[0].GetProperty("url").GetString();
        Assert.Equal("/", serverUrl);

        // Bearer JWT security scheme is configured
        Assert.True(doc.RootElement.GetProperty("components").GetProperty("securitySchemes").TryGetProperty("Bearer", out _));

        // Paths include all 5 services using Ocelot upstream paths
        var paths = doc.RootElement.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/api/auth/login", out _));
        Assert.True(paths.TryGetProperty("/api/auth/register", out _));
        Assert.True(paths.TryGetProperty("/api/product", out var productPath));
        Assert.True(paths.TryGetProperty("/api/Coupon", out var couponPath));
        Assert.True(paths.TryGetProperty("/api/cart/{userId}", out _));
        Assert.True(paths.TryGetProperty("/api/order/CreateOrder", out var createOrderPath));

        // Internal-only auth routes MUST NOT appear in Gateway Swagger
        Assert.False(paths.TryGetProperty("/api/auth/external-login", out _));
        Assert.False(paths.TryGetProperty("/api/auth/assignRole", out _));

        // Mutating endpoints must advertise Bearer security
        Assert.True(productPath.GetProperty("post").TryGetProperty("security", out _));
        Assert.True(productPath.GetProperty("put").TryGetProperty("security", out _));
        Assert.True(couponPath.GetProperty("post").TryGetProperty("security", out _));
        Assert.True(createOrderPath.GetProperty("post").TryGetProperty("security", out _));
    }

    [Fact]
    public async Task Gateway_AuthRoutes_ExposeLoginAndRegister_AndBlockExternalLoginAndAssignRole()
    {
        using var gateway = _cluster.GatewayFactory.CreateClient();
        var email = $"gw-swagger-{Guid.NewGuid():N}@mango.test";
        var password = "SwaggerUser#2026!";

        // 1. Register via Gateway ("Try it out" path)
        var regResp = await gateway.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            name = "Gateway Swagger User",
            phoneNumber = "08123456789",
            password,
            role = "ADMIN" // ignored; AuthService forces CUSTOMER
        });
        Assert.Equal(HttpStatusCode.OK, regResp.StatusCode);

        // 2. Login via Gateway ("Try it out" path)
        var loginResp = await gateway.PostAsJsonAsync("/api/auth/login", new
        {
            username = email,
            password
        });
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        using var loginDoc = JsonDocument.Parse(await loginResp.Content.ReadAsStringAsync());
        var token = loginDoc.RootElement.GetProperty("result").GetProperty("token").GetString();
        Assert.False(string.IsNullOrWhiteSpace(token));

        // 3. Newly registered user (CUSTOMER) calling Admin-only mutating endpoint via Gateway gets 403 Forbidden
        gateway.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var forbiddenProd = await gateway.PostAsJsonAsync("/api/product", new
        {
            productName = "Unauthorized Item",
            price = 10,
            description = "Blocked",
            categoryName = "Entree"
        });
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenProd.StatusCode);

        // 4. external-login and assignRole MUST NOT be routed by Gateway (404 NotFound)
        var extResp = await gateway.PostAsJsonAsync("/api/auth/external-login", new
        {
            provider = "Facebook",
            providerKey = "fake",
            email = "admin@mango.local",
            name = "Fake"
        });
        Assert.Equal(HttpStatusCode.NotFound, extResp.StatusCode);

        var assignResp = await gateway.PostAsJsonAsync("/api/auth/assignRole", new
        {
            email,
            name = "Gateway Swagger User",
            phoneNumber = "08123456789",
            password,
            role = "ADMIN"
        });
        Assert.Equal(HttpStatusCode.NotFound, assignResp.StatusCode);
    }

    [Fact]
    public async Task Gateway_RateLimiting_Enforces429OnLoginAndRegister_WithoutBlockingProducts()
    {
        using var limitedGatewayFactory = _cluster.GatewayFactory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:AuthPermitLimit", "3");
            builder.UseSetting("RateLimiting:AuthWindowSeconds", "60");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:AuthPermitLimit"] = "3",
                    ["RateLimiting:AuthWindowSeconds"] = "60"
                });
            });
        });

        using var client = limitedGatewayFactory.CreateClient();

        // First 3 auth requests are permitted (not 429)
        for (var i = 0; i < 3; i++)
        {
            var r = await client.PostAsJsonAsync("/api/auth/login", new
            {
                username = "nonexistent@mango.test",
                password = "WrongPassword#1"
            });
            Assert.NotEqual(HttpStatusCode.TooManyRequests, r.StatusCode);
        }

        // 4th login request within the window MUST return 429 Too Many Requests
        var fourthLogin = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "nonexistent@mango.test",
            password = "WrongPassword#1"
        });
        Assert.Equal(HttpStatusCode.TooManyRequests, fourthLogin.StatusCode);

        // Register shares the same IP auth limiter and MUST also return 429
        var throttledRegister = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email = "throttled@mango.test",
            name = "Throttled",
            phoneNumber = "08123456789",
            password = "User#1234"
        });
        Assert.Equal(HttpStatusCode.TooManyRequests, throttledRegister.StatusCode);

        // Non-auth endpoint (/api/product) is NOT blocked by auth rate limiter
        var productsResp = await client.GetAsync("/api/product");
        Assert.Equal(HttpStatusCode.OK, productsResp.StatusCode);
    }
}
