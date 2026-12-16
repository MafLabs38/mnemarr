using Microsoft.Extensions.Diagnostics.HealthChecks;
using Mnemarr.Core.Health;

namespace Mnemarr.Api.V1.SystemInfo;

/// <summary>
/// What the readiness probe says, check by check (F-HLT-01): the same registrations as <c>/health/ready</c>, with the words of each check and the stable reason code
/// when it gave one. <c>status</c> and the status of a check are <c>healthy</c>, <c>degraded</c> or <c>unhealthy</c>. An exception is never sent, only the sentence the check wrote.
/// </summary>
public sealed record SystemHealthResource(string Status, IReadOnlyList<HealthCheckResource> Checks)
{
    public static SystemHealthResource From(HealthReport report) =>
        new(Name(report.Status), report.Entries.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => HealthCheckResource.From(entry.Key, entry.Value)).ToList());

    internal static string Name(HealthStatus status) => status.ToString().ToLowerInvariant();
}

/// <summary>One check of the readiness: its name, its status, the reason code (when it gave one) and the sentence it wrote.</summary>
public sealed record HealthCheckResource(string Name, string Status, string? Reason, string? Description)
{
    public static HealthCheckResource From(string name, HealthReportEntry entry) =>
        new(name, SystemHealthResource.Name(entry.Status), entry.Data.TryGetValue(HealthReasons.Key, out var reason) ? reason as string : null, entry.Description);
}
