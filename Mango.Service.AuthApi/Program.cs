using Mango.Service.AuthApi.Middleware;
using Mango.Service.AuthApi.Models;
using Mango.Service.AuthApi.Services;
using Mango.Service.AuthApi.Services.IServices;
using Mango.Service.AuthApi.Utility;
using Mango.Service.CouponAPI.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddSwaggerGen();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

//-------Mannual Services to be added------

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        npgsql =>
        {
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "auth");
            npgsql.EnableRetryOnFailure(
                maxRetryCount: 6,
                maxRetryDelay: TimeSpan.FromSeconds(15),
                errorCodesToAdd: null);
        });
});
//Basicly Menyatakan bahwa Data JwtOption akan diambil dari appsetting.json pada bagian ApiSetting:JwtOptions
builder.Services.Configure<JwtOption>(builder.Configuration.GetSection("ApiSetting:JwtOptions"));

builder.Services.AddIdentity<ApplicationUser,IdentityRole>().AddEntityFrameworkStores<ApplicationDbContext>().AddDefaultTokenProviders();

var jwtSecret = builder.Configuration["ApiSetting:JwtOptions:Secret"];
var jwtIssuer = builder.Configuration["ApiSetting:JwtOptions:Issuer"];
var jwtAudience = builder.Configuration["ApiSetting:JwtOptions:Audience"];
if (!string.IsNullOrWhiteSpace(jwtSecret))
{
    builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    }).AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.ASCII.GetBytes(jwtSecret)),
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience
        };
    });
}
builder.Services.AddAuthorization();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddScoped<IAuthService,AuthService>();
builder.Services.AddScoped<IJwtTokenGenerator,JwtTokenGenerator>();
builder.Services.AddEndpointsApiExplorer();

var app = builder.Build();

app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

if (!app.Environment.IsEnvironment("Testing"))
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();

app.UseHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json";
        var payload = new
        {
            status = report.Status.ToString(),
            service = "Mango.Service.AuthApi",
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

app.MapControllers();

applyMigrations();

app.Run();

void applyMigrations()
{
    if (app.Environment.IsEnvironment("Testing") ||
        EF.IsDesignTime ||
        string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("DefaultConnection")))
    {
        return;
    }

    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    if (dbContext.Database.GetPendingMigrations().Any())
    {
        dbContext.Database.Migrate();
    }

    var enableDemoSeed = app.Environment.IsDevelopment() ||
        app.Configuration.GetValue<bool>("SeedSettings:EnableDemoSeed");
    if (enableDemoSeed)
    {
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        SeedData(roleManager, userManager).GetAwaiter().GetResult();
    }
}

async Task SeedData(RoleManager<IdentityRole> roleManager, UserManager<ApplicationUser> userManager)
{
    string[] roles = new[] { "ADMIN", "CUSTOMER" };
    foreach (var role in roles)
    {
        if (!await roleManager.RoleExistsAsync(role))
        {
            await roleManager.CreateAsync(new IdentityRole(role));
        }
    }

    var adminPassword = app.Configuration["SeedSettings:AdminPassword"]
        ?? (app.Environment.IsDevelopment() ? "Admin123*" : null);
    var customerPassword = app.Configuration["SeedSettings:CustomerPassword"]
        ?? (app.Environment.IsDevelopment() ? "Customer123*" : null);

    if (string.IsNullOrWhiteSpace(adminPassword))
    {
        return;
    }

    // 1. Super Admin Account
    var adminEmail = app.Configuration["SeedSettings:AdminEmail"] ?? "admin@mango.com";
    var adminUser = await userManager.FindByEmailAsync(adminEmail);
    if (adminUser == null)
    {
        adminUser = new ApplicationUser
        {
            UserName = adminEmail,
            Email = adminEmail,
            NormalizedEmail = adminEmail.ToUpper(),
            NormalizedUserName = adminEmail.ToUpper(),
            Name = "Super Admin",
            PhoneNumber = "081234567890",
            EmailConfirmed = true
        };
        var createResult = await userManager.CreateAsync(adminUser, adminPassword);
        if (createResult.Succeeded)
        {
            await userManager.AddToRoleAsync(adminUser, "ADMIN");
        }
    }
    else if (!await userManager.IsInRoleAsync(adminUser, "ADMIN"))
    {
        await userManager.AddToRoleAsync(adminUser, "ADMIN");
    }

    if (string.IsNullOrWhiteSpace(customerPassword))
    {
        return;
    }

    // 2. Customer 1 Account
    var customer1Email = "customer1@mango.com";
    var customer1User = await userManager.FindByEmailAsync(customer1Email);
    if (customer1User == null)
    {
        customer1User = new ApplicationUser
        {
            UserName = customer1Email,
            Email = customer1Email,
            NormalizedEmail = customer1Email.ToUpper(),
            NormalizedUserName = customer1Email.ToUpper(),
            Name = "Customer Satu",
            PhoneNumber = "081234567891",
            EmailConfirmed = true
        };
        var createResult = await userManager.CreateAsync(customer1User, customerPassword);
        if (createResult.Succeeded)
        {
            await userManager.AddToRoleAsync(customer1User, "CUSTOMER");
        }
    }
    else if (!await userManager.IsInRoleAsync(customer1User, "CUSTOMER"))
    {
        await userManager.AddToRoleAsync(customer1User, "CUSTOMER");
    }

    // 3. Customer 2 Account
    var customer2Email = "customer2@mango.com";
    var customer2User = await userManager.FindByEmailAsync(customer2Email);
    if (customer2User == null)
    {
        customer2User = new ApplicationUser
        {
            UserName = customer2Email,
            Email = customer2Email,
            NormalizedEmail = customer2Email.ToUpper(),
            NormalizedUserName = customer2Email.ToUpper(),
            Name = "Customer Dua",
            PhoneNumber = "081234567892",
            EmailConfirmed = true
        };
        var createResult = await userManager.CreateAsync(customer2User, customerPassword);
        if (createResult.Succeeded)
        {
            await userManager.AddToRoleAsync(customer2User, "CUSTOMER");
        }
    }
    else if (!await userManager.IsInRoleAsync(customer2User, "CUSTOMER"))
    {
        await userManager.AddToRoleAsync(customer2User, "CUSTOMER");
    }
}

namespace Mango.Service.AuthApi
{
    public sealed class AuthApiEntryPoint { }
}
