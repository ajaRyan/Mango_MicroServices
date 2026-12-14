
using Mango.Service.OrderApi.Data;
using Mango.Service.OrderApi.Extention;
using Mango.Service.OrderApi.Middleware;
using Mango.Service.OrderApi.Services;
using Mango.Service.OrderApi.Services.IServices;
using Mango.Service.OrderApi.Utility;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
builder.Services.AddMemoryCache();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
# region Add Swagger untuk Bisa memakai Swagger UI Api
// Configure Swagger with JWT Bearer support so protected endpoints can be tested from Swagger UI
builder.Services.AddSwaggerGen(option =>
{
    option.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Enter the JWT token"
    });

    option.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});
# endregion
# region Database Configuration
if (builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddDbContext<ApplicationDbContext>(Option =>
    {
        Option.UseNpgsql(
            builder.Configuration.GetConnectionString("DefaultConnection"),
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "orders"));
    });
}
else
{
    builder.Services.AddDbContextPool<ApplicationDbContext>(Option =>
    {
        Option.UseNpgsql(
            builder.Configuration.GetConnectionString("DefaultConnection"),
            npgsql =>
            {
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "orders");
                npgsql.EnableRetryOnFailure(
                    maxRetryCount: 6,
                    maxRetryDelay: TimeSpan.FromSeconds(15),
                    errorCodesToAdd: null);
            });
    }, poolSize: 16);
}
# endregion
var productApiUrl = builder.Configuration["ServiceUrls:ProductAPI"] ?? "https://localhost:7000";
var couponApiUrl = builder.Configuration["ServiceUrls:CouponAPI"] ?? "https://localhost:7001";
var shoppingCartApiUrl = builder.Configuration["ServiceUrls:ShoppingCartAPI"] ?? "https://localhost:7003";
builder.Services.AddTransient<ColdStartRetryDelegatingHandler>();
builder.Services.AddHttpClient("ProductAPI", c =>
{
    c.BaseAddress = new Uri(productApiUrl);
    c.Timeout = TimeSpan.FromSeconds(90);
}).AddHttpMessageHandler<BackEndApiAuthenticationHttpClientHandler>()
  .AddHttpMessageHandler<ColdStartRetryDelegatingHandler>();
builder.Services.AddHttpClient("CouponAPI", c =>
{
    c.BaseAddress = new Uri(couponApiUrl);
    c.Timeout = TimeSpan.FromSeconds(90);
}).AddHttpMessageHandler<BackEndApiAuthenticationHttpClientHandler>()
  .AddHttpMessageHandler<ColdStartRetryDelegatingHandler>();
builder.Services.AddHttpClient("ShoppingCartAPI", c =>
{
    c.BaseAddress = new Uri(shoppingCartApiUrl);
    c.Timeout = TimeSpan.FromSeconds(90);
}).AddHttpMessageHandler<BackEndApiAuthenticationHttpClientHandler>()
  .AddHttpMessageHandler<ColdStartRetryDelegatingHandler>();

builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<ICouponService, CouponService>();
builder.Services.AddScoped<ICartService, CartService>();

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<BackEndApiAuthenticationHttpClientHandler>();

builder.AddAuthentication();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();

// Serve OpenAPI JSON spec for Gateway Swagger aggregation (backend itself is internal-only)
app.UseSwagger();
if (app.Environment.IsDevelopment())
{
    app.UseSwaggerUI();
}
Stripe.StripeConfiguration.ApiKey =
    builder.Configuration.GetSection("Stripe:SecretKey").Get<string>();

if (!app.Environment.IsEnvironment("Testing"))
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();

static Task WriteHealthResponseAsync(HttpContext context, Microsoft.Extensions.Diagnostics.HealthChecks.HealthReport report)
{
    context.Response.ContentType = "application/json";
    var payload = new
    {
        status = report.Status.ToString(),
        service = "Mango.Service.OrderApi",
        totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
        checks = report.Entries.Select(e => new
        {
            name = e.Key,
            status = e.Value.Status.ToString(),
            description = e.Value.Description
        })
    };
    return context.Response.WriteAsync(JsonSerializer.Serialize(payload));
}

app.UseHealthChecks("/health", new HealthCheckOptions
{
    Predicate = _ => false,
    ResponseWriter = WriteHealthResponseAsync
});

app.UseHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = WriteHealthResponseAsync
});

app.MapControllers();

ApplyMigrationsAndSeedData();

app.Run();

void ApplyMigrationsAndSeedData()
{
    var autoMigrate = app.Configuration.GetValue<bool?>("Database:AutoMigrateOnStartup")
        ?? app.Environment.IsDevelopment();

    if (!autoMigrate ||
        app.Environment.IsEnvironment("Testing") ||
        EF.IsDesignTime ||
        string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("DefaultConnection")))
    {
        return;
    }

    using (var scope = app.Services.CreateScope())
    {
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (dbContext.Database.GetPendingMigrations().Any())
        {
            dbContext.Database.Migrate();
        }
    }
}

namespace Mango.Service.OrderApi
{
    public sealed class OrderApiEntryPoint { }
}