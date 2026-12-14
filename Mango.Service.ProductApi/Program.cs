
using Mango.Service.ProductApi.Data;
using Mango.Service.ProductApi.Data.Seeding;
using Mango.Service.ProductApi.Extention;
using Mango.Service.ProductApi.Middleware;
using Mango.Service.ProductApi.Services;
using Mango.Service.ProductApi.Utility;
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
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "product"));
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
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "product");
                npgsql.EnableRetryOnFailure(
                    maxRetryCount: 6,
                    maxRetryDelay: TimeSpan.FromSeconds(15),
                    errorCodesToAdd: null);
            });
    }, poolSize: 16);
}
# endregion

builder.Services.AddSingleton<IProductImageService, CloudinaryProductImageService>();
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

if (!app.Environment.IsEnvironment("Testing"))
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseStaticFiles();

static Task WriteHealthResponseAsync(HttpContext context, Microsoft.Extensions.Diagnostics.HealthChecks.HealthReport report)
{
    context.Response.ContentType = "application/json";
    var payload = new
    {
        status = report.Status.ToString(),
        service = "Mango.Service.ProductApi",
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

if (args.Contains("--seed-products", StringComparer.OrdinalIgnoreCase))
{
    await RunDummyProductSeederAsync();
    return;
}

app.Run();

async Task RunDummyProductSeederAsync()
{
    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<ProductDummySeeder>>();
    var imageService = scope.ServiceProvider.GetRequiredService<IProductImageService>();

    using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    var fetcher = new DummyJsonProductFetcher(httpClient);
    var imageStorage = new ProductImageStorage(imageService);
    var seeder = new ProductDummySeeder(dbContext, fetcher, imageStorage, logger);

    var result = await seeder.SeedAsync();
    Console.WriteLine(
        $"Seed complete -> Fetched: {result.Fetched}, Inserted: {result.Inserted}, Skipped: {result.Skipped}, Total in DB: {result.TotalInDatabase}");
}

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

namespace Mango.Service.ProductApi
{
    public sealed class ProductApiEntryPoint { }
}