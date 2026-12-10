using System.ComponentModel;
using Mnemarr.Core;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Embeddings;
using Mnemarr.Core.Git;
using Mnemarr.Core.Indexing;
using Mnemarr.Core.Sources;
using Mnemarr.Core.SystemInfo;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Mnemarr.Api.V1.Mcp;

/// <summary>
/// The tools that look after Mnemarr itself (ADR 0035, D-20, ADR 0050): its state and its sources (declare, change, forget, read again, bring a Git source up to date). They are the same services as
/// the REST API, under the same permissions; the ones that change something are offered only when the operator turned the writing tools on, as for notes. What asks a person's approval before it runs is decided by the chat,
/// not here: a key of an assistant calls them with the permissions of its role, nothing more. The names of the arguments are the contract of the tools since the first version (snake case): they are not renamed.
/// </summary>
[McpServerToolType]
public sealed class SourceTools
{
    private const string ModeHelp = "ReadOnly or ReadWrite.";

    private readonly SourceCatalog _catalog;
    private readonly SourceIndexer _indexer;
    private readonly SourceSync _sync;
    private readonly ISystemStatusService _status;
    private readonly EmbeddingIndexer _embeddings;
    private readonly McpCallers _callers;

    public SourceTools(SourceCatalog catalog, SourceIndexer indexer, SourceSync sync, ISystemStatusService status, EmbeddingIndexer embeddings, McpCallers callers)
    {
        _catalog = catalog;
        _indexer = indexer;
        _sync = sync;
        _status = status;
        _embeddings = embeddings;
        _callers = callers;
    }

    [McpServerTool(Name = "get_status", Title = "Status of Mnemarr", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [McpAccess(Permissions.SystemRead)]
    [Description("The state of Mnemarr: its version, how long it has run, how many sources it holds and where the search by meaning is at (off, starting, ready with the passages read of those that exist, or failed).")]
    public object GetStatus()
    {
        var caller = _callers.Current;
        var status = _status.GetStatus();
        var meaning = _embeddings.Report(caller.Scope);
        return new
        {
            version = status.Version,
            uptimeSeconds = (long)status.Uptime.TotalSeconds,
            sources = _catalog.List(caller.Scope).Count,
            searchByMeaning = new { state = meaning.State.ToString().ToLowerInvariant(), model = meaning.Model, passages = meaning.Progress?.Chunks ?? 0, read = meaning.Progress?.Embedded ?? 0, reason = meaning.Reason },
        };
    }

    [McpServerTool(Name = "create_source", Title = "Declare a source", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpAccess(Permissions.SourcesManage, Writes = true, SourceTool = true)]
    [Description("Declares a source of notes: a folder that Mnemarr may use (list_sources shows the existing ones), optionally the checkout of a Git repository, so that notes written in it are committed and pushed.")]
    public object CreateSource(
        [Description("The name of the source.")] string name,
        [Description("Knowledge (a vault of notes such as courses), Memory (the memory vault), ApplicationDocs, Ideas (the ideas vault of the incubator; at most one) or AgentsJournal (the journal of the agents; at most one).")] string kind,
        [Description(ModeHelp)] string mode,
        [Description("The folder, inside the folders the operator allows.")] string path,
        [Description("The address (https) of a Git repository: the source is then its checkout, kept in step by pull and push.")] string? repository_url = null,
        [Description("Its branch (the default one when empty).")] string? repository_branch = null,
        [Description("The name of the credential the host holds for it, never a secret.")] string? repository_credential = null)
    {
        var caller = _callers.Current;
        return NoteTools.Reject(() => Described(_catalog.Add(name, ParseKind(kind), ParseMode(mode), path, caller.Scope, caller.Name, Repository(repository_url, repository_branch, repository_credential))));
    }

    [McpServerTool(Name = "update_source", Title = "Change a source", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [McpAccess(Permissions.SourcesManage, Writes = true, SourceTool = true)]
    [Description("Changes a source: its name, its mode or its folder (not its kind). What is not given stays as it is.")]
    public object UpdateSource(
        [Description("A source name.")] string source,
        [Description("The new name.")] string? name = null,
        [Description(ModeHelp)] string? mode = null,
        [Description("The new folder.")] string? path = null,
        [Description("The address (https) of a Git repository: the source is then its checkout, kept in step by pull and push.")] string? repository_url = null,
        [Description("Its branch (the default one when empty).")] string? repository_branch = null,
        [Description("The name of the credential the host holds for it, never a secret.")] string? repository_credential = null)
    {
        var caller = _callers.Current;
        return NoteTools.Reject(() =>
        {
            var existing = _catalog.Get(McpSources.IdOf(_catalog, source, caller.Scope), caller.Scope);
            return Described(_catalog.Update(existing.Id, name ?? existing.Name, mode is { } named ? ParseMode(named) : existing.Mode, path ?? existing.Path, caller.Scope, caller.Name, Repository(repository_url, repository_branch, repository_credential) ?? existing.Repository));
        });
    }

    [McpServerTool(Name = "delete_source", Title = "Forget a source", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [McpAccess(Permissions.SourcesManage, Writes = true, SourceTool = true)]
    [Description("Forgets a source with its notes in Mnemarr's index. The folder and its files are not touched. The memory vault cannot be forgotten.")]
    public object DeleteSource([Description("A source name.")] string source)
    {
        var caller = _callers.Current;
        return NoteTools.Reject(() =>
        {
            _catalog.Remove(McpSources.IdOf(_catalog, source, caller.Scope), caller.Scope, caller.Name);
            return (object)new { removed = true };
        });
    }

    [McpServerTool(Name = "index_source", Title = "Read a source again", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [McpAccess(Permissions.SourcesManage, Writes = true, SourceTool = true)]
    [Description("Reads the folder of a source again now, without waiting for the next scan, so that what changed is found.")]
    public async Task<object> IndexSource([Description("A source name.")] string source, CancellationToken cancellationToken)
    {
        var caller = _callers.Current;
        return await NoteTools.RejectAsync(async () =>
        {
            var report = await _indexer.IndexAsync(_catalog.Get(McpSources.IdOf(_catalog, source, caller.Scope), caller.Scope), false, waitForTurn: false, cancellationToken);
            return (object)new { added = report.Added, updated = report.Updated, removed = report.Removed, unchanged = report.Unchanged };
        });
    }

    [McpServerTool(Name = "sync_source", Title = "Bring a Git source up to date", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = true)]
    [McpAccess(Permissions.SourcesManage, Writes = true, SourceTool = true)]
    [Description("Brings the checkout of a Git source up to date now (a clone, a fast-forward, or, when both sides changed but not the same files, a merge; when the same file changed on both sides it says so, and get_conflicts and resolve_conflicts settle it), and reads what came in.")]
    public async Task<object> SyncSource([Description("A source name.")] string source, CancellationToken cancellationToken)
    {
        var caller = _callers.Current;
        return await NoteTools.RejectAsync(async () =>
        {
            var report = await _sync.SyncAsync(_catalog.Get(McpSources.IdOf(_catalog, source, caller.Scope), caller.Scope), waitForTurn: false, cancellationToken);
            return (object)new { action = report.Action.ToString(), head = report.Head };
        });
    }

    private static object Described(Source source) => new { name = source.Name, kind = source.Kind.ToString(), mode = source.Mode.ToString(), path = source.Path, repository = source.Repository?.Url };

    private static GitRepository? Repository(string? url, string? branch, string? credential) => url is null ? null : new GitRepository(url, branch, credential);

    private static SourceKind ParseKind(string text) =>
        Enum.TryParse<SourceKind>(text, ignoreCase: false, out var kind) && Enum.IsDefined(kind) && kind != SourceKind.Conversations
            ? kind
            : throw new RejectedException(Problem.Invalid, "The kind of a source is Knowledge, Memory, ApplicationDocs, Ideas or AgentsJournal.");

    private static SourceMode ParseMode(string text) =>
        Enum.TryParse<SourceMode>(text, ignoreCase: false, out var mode) && Enum.IsDefined(mode) ? mode : throw new RejectedException(Problem.Invalid, "The mode of a source is ReadOnly or ReadWrite.");
}
