using Mango.Web.Data;
using Mango.Web.Middleware;
using Mango.Web.Services;
using Mango.Web.Services.IServices;
using Mango.Web.Utility;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddHealthChecks();
//Manual Add Services DI here

builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<CorrelationIdDelegatingHandler>();
builder.Services.AddTransient<ColdStartRetryDelegatingHandler>();

builder.Services.AddHttpClient("MangoAPI", client =>
    {
        client.Timeout = TimeSpan.FromSeconds(120);
    })
    .AddHttpMessageHandler<CorrelationIdDelegatingHandler>()
    .AddHttpMessageHandler<ColdStartRetryDelegatingHandler>();
builder.Services.AddHttpClient<ICouponService, CouponService>();
builder.Services.AddHttpClient<IAuthService, AuthService>();
builder.Services.AddHttpClient<IProductService, ProductService>();
builder.Services.AddHttpClient<IShoppingCartService, ShoppingCartService>();
builder.Services.AddHttpClient<IOrderService, OrderService>();

static string NormalizeServiceUrl(string? raw)
{
    if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
    var trimmed = raw.Trim().TrimEnd('/');
    return trimmed.Contains("://", StringComparison.Ordinal) ? trimmed : $"https://{trimmed}";
}

SD.CouponAPIBase = NormalizeServiceUrl(builder.Configuration["ServiceUrl:CouponApi"]);
SD.AuthApiBase = NormalizeServiceUrl(builder.Configuration["ServiceUrl:AuthApi"]);
SD.ProductAPIBase = NormalizeServiceUrl(builder.Configuration["ServiceUrl:ProductApi"]);
SD.ShoppingCartApiBase = NormalizeServiceUrl(builder.Configuration["ServiceUrl:ShoppingCartApi"]);
SD.OrderAPIBase = NormalizeServiceUrl(builder.Configuration["ServiceUrl:OrderApi"]);

builder.Services.AddScoped<IBaseService, BaseService>();
builder.Services.AddScoped<ICouponService, CouponService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ITokenProvider, TokenProvider>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IShoppingCartService, ShoppingCartService>();
builder.Services.AddScoped<IOrderService, OrderService>();

// Persist ASP.NET Core Data Protection keys in PostgreSQL so auth cookies survive Render spin-down/restarts
var dataProtectionConn = builder.Configuration.GetConnectionString("DataProtectionConnection")
    ?? builder.Configuration.GetConnectionString("DefaultConnection");

if (!builder.Environment.IsEnvironment("Testing") &&
    (!string.IsNullOrWhiteSpace(dataProtectionConn) || EF.IsDesignTime))
{
    builder.Services.AddDbContext<DataProtectionKeyContext>(options =>
    {
        options.UseNpgsql(
            dataProtectionConn,
            npgsql =>
            {
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "dataprotection");
                npgsql.EnableRetryOnFailure(
                    maxRetryCount: 6,
                    maxRetryDelay: TimeSpan.FromSeconds(15),
                    errorCodesToAdd: null);
            });
    });

    builder.Services.AddDataProtection()
        .SetApplicationName("Mango.Web")
        .PersistKeysToDbContext<DataProtectionKeyContext>();
}

// Configure Cookie Authentication agar bisa di gunakan di seluruh aplikasi yang menggunakan Coockie Authentication
var authBuilder = builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        options.LoginPath = "/Auth/Login";
        options.AccessDeniedPath = "/Auth/AccessDenied";
    })
    .AddCookie("External", options =>
    {
        options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
    });

var facebookAppId = builder.Configuration["Authentication:Facebook:AppId"];
var facebookAppSecret = builder.Configuration["Authentication:Facebook:AppSecret"];
if (!string.IsNullOrWhiteSpace(facebookAppId) && !string.IsNullOrWhiteSpace(facebookAppSecret))
{
    authBuilder.AddFacebook(options =>
    {
        options.SignInScheme = "External";
        options.AppId = facebookAppId;
        options.AppSecret = facebookAppSecret;
    });
}

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

if (!app.Environment.IsEnvironment("Testing"))
{
    app.UseHttpsRedirection();
}
app.UseStaticFiles();
app.UseRouting();

// Enable authentication/authorization
app.UseAuthentication();
app.UseAuthorization();

app.UseHealthChecks("/health");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

if (!app.Environment.IsEnvironment("Testing") &&
    !EF.IsDesignTime &&
    !string.IsNullOrWhiteSpace(dataProtectionConn))
{
    using var scope = app.Services.CreateScope();
    var dpContext = scope.ServiceProvider.GetRequiredService<DataProtectionKeyContext>();
    if (dpContext.Database.GetPendingMigrations().Any())
    {
        dpContext.Database.Migrate();
    }
}

app.Run();

namespace Mango.Web
{
    public sealed class WebEntryPoint { }
}
