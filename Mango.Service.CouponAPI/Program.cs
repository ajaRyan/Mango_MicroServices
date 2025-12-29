using AutoMapper;
using Mango.Service.CouponAPI;
using Mango.Service.CouponAPI.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

using System.Text;
using System.Linq;
using Mango.Service.CouponAPI.Extention;



var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();

# region Add Swagger untuk Bisa memakai Swagger UI Api
// Configure Swagger with JWT Bearer support so protected endpoints can be tested from Swagger UI
builder.Services.AddSwaggerGen(option =>
{
    option.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Description = "Enter the JWT token as: Bearer {token}",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    option.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            new string[] {}
        }
    });
});
# endregion
Stripe.StripeConfiguration.ApiKey =
    builder.Configuration.GetSection("Stripe:SecretKey").Get<string>();
# region Database Configuration
//Configuring SQL Server Database
builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"));
});
# endregion

# region Mapping Configuration for AutoMapper
//Menambahkan konfigurasi AutoMapper
IMapper mapper = MappingConfig.RegisterMaps().CreateMapper();
//Menambahkan instance mapper ke dalam layanan DI
builder.Services.AddSingleton(mapper);
//Menambahkan layanan AutoMapper dan memindai assembly saat ini untuk profil pemetaan
builder.Services.AddAutoMapper(AppDomain.CurrentDomain.GetAssemblies());
# endregion

//Menambahkan layanan Authentication dengan JWT Bearer
//Note: DIY Method
builder.AddAuthentication();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseHttpsRedirection();

//Tambahkan Middleware Authentication dan Authorization
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
applyMigrations();
app.Run();

void applyMigrations()
{
    using (var scope = app.Services.CreateScope())
    {
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (dbContext.Database.GetPendingMigrations().Any())
        {
            dbContext.Database.Migrate();
        }
    }


}