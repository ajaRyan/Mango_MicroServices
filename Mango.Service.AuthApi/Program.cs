using Mango.Service.AuthApi.Models;
using Mango.Service.AuthApi.RabbitMQSender;
using Mango.Service.AuthApi.Services;
using Mango.Service.AuthApi.Services.IServices;
using Mango.Service.CouponAPI.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddSwaggerGen();

//-------Mannual Services to be added------

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"));
});
//Basicly Menyatakan bahwa Data JwtOption akan diambil dari appsetting.json pada bagian ApiSetting:JwtOptions
builder.Services.Configure<JwtOption>(builder.Configuration.GetSection("ApiSetting:JwtOptions"));

builder.Services.AddIdentity<ApplicationUser,IdentityRole>().AddEntityFrameworkStores<ApplicationDbContext>().AddDefaultTokenProviders();

builder.Services.AddScoped<IAuthService,AuthService>();
builder.Services.AddScoped<IRabbitMQAuthMessageSender,RabbitMQAuthMessageSender>();
builder.Services.AddScoped<IJwtTokenGenerator,JwtTokenGenerator>();
builder.Services.AddEndpointsApiExplorer();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

applyMigrations();

app.Run();

void applyMigrations()
{
    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    if (dbContext.Database.GetPendingMigrations().Count() > 0)
    {
        dbContext.Database.Migrate();
    }

}
