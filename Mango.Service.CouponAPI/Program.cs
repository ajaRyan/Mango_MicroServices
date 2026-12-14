using Mango.Service.CouponAPI.Data;
using Mango.Service.CouponAPI.Extention;
using Mango.Service.CouponAPI.Middleware;
using Mango.Service.CouponAPI.Utility;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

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
Stripe.StripeConfiguration.ApiKey =
    builder.Configuration.GetSection("Stripe:SecretKey").Get<string>();
# region Database Configuration
//Configuring PostgreSQL Database
if (builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddDbContext<ApplicationDbContext>(options =>
    {
        options.UseNpgsql(
            builder.Configuration.GetConnectionString("DefaultConnection"),
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "coupon"));
    });
}
else
{
    builder.Services.AddDbContextPool<ApplicationDbContext>(options =>
    {
        options.UseNpgsql(
            builder.Configuration.GetConnectionString("DefaultConnection"),
            npgsql =>
            {
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "coupon");
                npgsql.EnableRetryOnFailure(
                    maxRetryCount: 6,
                    maxRetryDelay: TimeSpan.FromSeconds(15),
                    errorCodesToAdd: null);
            });
    }, poolSize: 16);
}
# endregion

//Menambahkan layanan Authentication dengan JWT Bearer
//Note: DIY Method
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

//Tambahkan Middleware Authentication dan Authorization
app.UseAuthentication();
app.UseAuthorization();

static Task WriteHealthResponseAsync(HttpContext context, Microsoft.Extensions.Diagnostics.HealthChecks.HealthReport report)
{
    context.Response.ContentType = "application/json";
    var payload = new
    {
        status = report.Status.ToString(),
        service = "Mango.Service.CouponAPI",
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
applyMigrations();
app.Run();

void applyMigrations()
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

namespace Mango.Service.CouponAPI
{
    public sealed class CouponApiEntryPoint { }
}