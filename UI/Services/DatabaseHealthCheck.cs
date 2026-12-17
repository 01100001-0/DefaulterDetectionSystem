using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace DefaulterDetectionSystem.UI.Services;

/// <summary>GET /health answers "Healthy" (200) or "Unhealthy" (503) for uptime monitors. No details are shown.</summary>
public sealed class DatabaseHealthCheck(NpgsqlDataSource source) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var command = source.CreateCommand("SELECT 1");
            await command.ExecuteScalarAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (NpgsqlException ex) { return HealthCheckResult.Unhealthy("Database unreachable.", ex); }
    }
}
