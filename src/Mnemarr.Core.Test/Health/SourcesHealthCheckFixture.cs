using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Audit;
using Mnemarr.Core.Configuration;
using Mnemarr.Core.Git;
using Mnemarr.Core.Health;
using Mnemarr.Core.Indexing;
using Mnemarr.Core.Sources;
using Mnemarr.Core.Storage;

namespace Mnemarr.Core.Test.Health;

public sealed class SourcesHealthCheckFixture : IDisposable
{
    private readonly TestWorkspace _workspace = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 4, 9, 0, 0, TimeSpan.Zero));

    public void Dispose() => _workspace.Dispose();

    private SourceCatalog Catalog(IDatabase? database = null)
    {
        database ??= _workspace.Database;
        return new SourceCatalog(new SqliteSourceStore(database), new SqliteAuditLog(database, _clock), _workspace.Paths(), _clock);
    }

    private static Task<HealthCheckResult> Check(SourceCatalog catalog, ScanOutcomes? outcomes = null, SyncOutcomes? syncs = null) =>
        new SourcesHealthCheck(catalog, outcomes ?? new ScanOutcomes(), syncs ?? new SyncOutcomes()).CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

    [Fact]
    public async Task should_be_degraded_with_the_kind_while_the_memory_vault_is_not_declared()
    {
        var result = await Check(Catalog());

        result.Status.Should().Be(HealthStatus.Degraded);
        result.Data["reason"].Should().Be("source-missing");
        result.Description.Should().Contain("Memory");
    }

    [Fact]
    public async Task should_say_a_failed_scan_too_while_the_memory_vault_is_not_declared()
    {
        var catalog = Catalog();
        var courses = catalog.Add("courses", SourceKind.Knowledge, SourceMode.ReadOnly, _workspace.Folder("k"), SourceScope.All, "root");
        var outcomes = new ScanOutcomes();
        outcomes.Failed(courses.Id, _clock.GetUtcNow(), ScanOutcome.FolderMissing);

        var result = await Check(catalog, outcomes);

        result.Data["reason"].Should().Be("source-missing");
        result.Description.Should().Contain("Memory").And.Contain("courses");
    }

    [Fact]
    public async Task should_be_degraded_with_the_name_of_a_git_source_that_cannot_be_brought_up_to_date_and_healthy_again_once_it_can()
    {
        var catalog = Catalog();
        catalog.Add("memory", SourceKind.Memory, SourceMode.ReadOnly, _workspace.Folder("m"), SourceScope.All, "root");
        var courses = catalog.Add("courses", SourceKind.Knowledge, SourceMode.ReadOnly, _workspace.Folder("k"), SourceScope.All, "root");
        var syncs = new SyncOutcomes();
        syncs.Failed(courses.Id, _clock.GetUtcNow(), GitFailure.Unreachable);

        var failing = await Check(catalog, syncs: syncs);
        syncs.Succeeded(courses.Id, _clock.GetUtcNow(), "abc123");
        var recovered = await Check(catalog, syncs: syncs);

        failing.Status.Should().Be(HealthStatus.Degraded);
        failing.Data["reason"].Should().Be("source-unreadable");
        failing.Description.Should().Contain("courses").And.NotContain(courses.Path);
        recovered.Status.Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public async Task should_count_a_failed_conversation_source_and_never_name_it()
    {
        var catalog = Catalog();
        catalog.Add("memory", SourceKind.Memory, SourceMode.ReadWrite, _workspace.Folder("m"), SourceScope.All, "root");
        var conversations = catalog.EnsureConversations();
        var syncs = new SyncOutcomes();
        syncs.Failed(conversations.Id, _clock.GetUtcNow(), GitFailure.Unreachable);

        var result = await Check(catalog, syncs: syncs);

        result.Status.Should().Be(HealthStatus.Degraded);
        result.Data["reason"].Should().Be("source-unreadable");
        result.Description.Should().Be("The last scan or sync of a source failed: 1 source of conversations.", "the count is said, the source is not named (its name and path are for those who read conversations)");
        result.Description.Should().NotContain(conversations.Path);
    }

    [Fact]
    public async Task should_name_a_failed_source_and_count_the_conversation_ones_in_the_same_sentence()
    {
        var catalog = Catalog();
        var memory = catalog.Add("memory", SourceKind.Memory, SourceMode.ReadWrite, _workspace.Folder("m"), SourceScope.All, "root");
        var conversations = catalog.EnsureConversations();
        var outcomes = new ScanOutcomes();
        outcomes.Failed(memory.Id, _clock.GetUtcNow(), ScanOutcome.FolderMissing);
        outcomes.Failed(conversations.Id, _clock.GetUtcNow(), ScanOutcome.FolderMissing);

        var result = await Check(catalog, outcomes);

        result.Description.Should().Be("The last scan or sync of a source failed: memory, 1 source of conversations.");
    }

    [Fact]
    public async Task should_say_a_missing_required_source_and_a_failed_conversation_source_together()
    {
        var catalog = Catalog();
        var conversations = catalog.EnsureConversations();
        var outcomes = new ScanOutcomes();
        outcomes.Failed(conversations.Id, _clock.GetUtcNow(), ScanOutcome.FolderMissing);

        var result = await Check(catalog, outcomes);

        result.Data["reason"].Should().Be("source-missing");
        result.Description.Should().Contain("Memory").And.Contain("1 source of conversations");
    }

    [Fact]
    public async Task should_be_healthy_once_the_base_is_there()
    {
        var catalog = Catalog();
        catalog.Add("memory", SourceKind.Memory, SourceMode.ReadWrite, _workspace.Folder("m"), SourceScope.All, "root");

        (await Check(catalog)).Status.Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public async Task should_be_degraded_with_the_name_of_a_source_whose_last_scan_failed_and_healthy_again_once_it_goes_well()
    {
        var catalog = Catalog();
        catalog.Add("memory", SourceKind.Memory, SourceMode.ReadOnly, _workspace.Folder("m"), SourceScope.All, "root");
        var courses = catalog.Add("courses", SourceKind.Knowledge, SourceMode.ReadOnly, _workspace.Folder("k"), SourceScope.All, "root");
        var outcomes = new ScanOutcomes();
        outcomes.Failed(courses.Id, _clock.GetUtcNow(), ScanOutcome.FolderMissing);

        var failing = await Check(catalog, outcomes);
        outcomes.Succeeded(courses.Id, _clock.GetUtcNow());
        var recovered = await Check(catalog, outcomes);

        failing.Status.Should().Be(HealthStatus.Degraded);
        failing.Data["reason"].Should().Be("source-unreadable");
        failing.Description.Should().Contain("courses").And.NotContain(courses.Path);
        recovered.Status.Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public async Task should_be_unhealthy_when_the_sources_cannot_be_read()
    {
        var gone = new Database(Options.Create(new MnemarrOptions { DataFolder = Path.Combine(_workspace.Root, "gone") }));

        var result = await Check(Catalog(gone));

        result.Status.Should().Be(HealthStatus.Unhealthy);
        result.Data["reason"].Should().Be("sources-unreadable");
    }
}
