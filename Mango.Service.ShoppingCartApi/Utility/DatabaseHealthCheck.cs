using Mango.Service.ShoppingCartApi.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Mango.Service.ShoppingCartApi.Utility;

/// <summary>
/// Health check verifying database connectivity for the ShoppingCart service.
/// </summary>
public sealed class DatabaseHealthCheck(ApplicationDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return await db.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy("Database reachable.")
                : HealthCheckResult.Unhealthy("Database unreachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Database check failed.", ex);
        }
    }
}
