using Mango.Service.AuthApi.Models;
using Microsoft.AspNetCore.Identity;

namespace Mango.Service.AuthApi.Services;

/// <summary>
/// Ensures base roles exist and bootstraps the initial ADMIN account purely from
/// environment variables (AdminBootstrap:Email and AdminBootstrap:Password) with no hardcoded secrets.
/// </summary>
public static class AdminBootstrapper
{
    public static async Task BootstrapAsync(
        RoleManager<IdentityRole> roleManager,
        UserManager<ApplicationUser> userManager,
        IConfiguration configuration,
        ILogger logger)
    {
        string[] roles = ["ADMIN", "CUSTOMER"];
        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        var adminEmail = configuration["AdminBootstrap:Email"]?.Trim();
        var adminPassword = configuration["AdminBootstrap:Password"];
        if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword))
        {
            return;
        }

        var adminName = configuration["AdminBootstrap:Name"];
        if (string.IsNullOrWhiteSpace(adminName))
        {
            adminName = "Super Admin";
        }

        var adminPhone = configuration["AdminBootstrap:PhoneNumber"] ?? string.Empty;

        var adminUser = await userManager.FindByEmailAsync(adminEmail);
        if (adminUser == null)
        {
            adminUser = new ApplicationUser
            {
                UserName = adminEmail,
                Email = adminEmail,
                NormalizedEmail = adminEmail.ToUpperInvariant(),
                NormalizedUserName = adminEmail.ToUpperInvariant(),
                Name = adminName.Trim(),
                PhoneNumber = adminPhone,
                EmailConfirmed = true
            };

            var createResult = await userManager.CreateAsync(adminUser, adminPassword);
            if (createResult.Succeeded)
            {
                await userManager.AddToRoleAsync(adminUser, "ADMIN");
                logger.LogInformation("Bootstrapped initial ADMIN account for {Email}.", adminEmail);
            }
            else
            {
                var errors = string.Join("; ", createResult.Errors.Select(e => e.Description));
                logger.LogWarning("Failed to bootstrap initial ADMIN account for {Email}: {Errors}", adminEmail, errors);
            }
        }
        else if (!await userManager.IsInRoleAsync(adminUser, "ADMIN"))
        {
            await userManager.AddToRoleAsync(adminUser, "ADMIN");
            logger.LogInformation("Assigned ADMIN role to existing bootstrap account {Email}.", adminEmail);
        }
    }
}
