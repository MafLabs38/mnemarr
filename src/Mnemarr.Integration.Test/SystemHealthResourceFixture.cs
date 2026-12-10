using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Mnemarr.Api.V1.SystemInfo;
using Mnemarr.Core.Health;

namespace Mnemarr.Integration.Test;

/// <summary>What the page of the system says of a check that is not healthy (F-HLT-01): the reason and the sentence, in lowercase statuses, and never the exception.</summary>
public sealed class SystemHealthResourceFixture
{
    [Fact]
    public void should_carry_the_reason_and_the_sentence_of_a_check_that_is_not_healthy_and_never_the_text_of_an_exception()
    {
        var report = new HealthReport(
            new Dictionary<string, HealthReportEntry>
            {
                ["sources"] = new(HealthStatus.Degraded, "A required source is not declared: Memory.", TimeSpan.Zero, null, new Dictionary<string, object> { [HealthReasons.Key] = "source-missing" }),
                ["database"] = new(HealthStatus.Unhealthy, "The database cannot be read.", TimeSpan.Zero, new InvalidOperationException("secret path /var/lib/mnemarr/key.db"), new Dictionary<string, object> { [HealthReasons.Key] = "database-unreadable" }),
                ["accounts"] = new(HealthStatus.Healthy, null, TimeSpan.Zero, null, new Dictionary<string, object>()),
            },
            TimeSpan.Zero);

        var resource = SystemHealthResource.From(report);

        resource.Status.Should().Be("unhealthy");
        resource.Checks.Select(check => check.Name).Should().Equal("accounts", "database", "sources");
        resource.Checks.Single(check => check.Name == "sources").Should().Be(new HealthCheckResource("sources", "degraded", "source-missing", "A required source is not declared: Memory."));
        resource.Checks.Single(check => check.Name == "database").Should().Be(new HealthCheckResource("database", "unhealthy", "database-unreadable", "The database cannot be read."));
        resource.Checks.Single(check => check.Name == "accounts").Should().Be(new HealthCheckResource("accounts", "healthy", null, null));
        JsonSerializer.Serialize(resource).Should().NotContain("secret path").And.NotContain("InvalidOperationException");
    }
}
