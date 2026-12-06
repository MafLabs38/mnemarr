using System.ComponentModel;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Notes;
using Mnemarr.Core.Sources;
using ModelContextProtocol.Server;

namespace Mnemarr.Api.V1.Mcp;

/// <summary>A file settled by an assistant: its path and its whole text, or <c>remove</c> to delete it.</summary>
public sealed record McpResolvedFile(string Path, string? Content = null, bool Remove = false);

/// <summary>
/// The git flow of a vault (ADR 0054): when the person changed a file on their computer and an assistant changed it here, a sync cannot merge the two by itself. The assistant reads the three versions of
/// each such file and writes the one that keeps what both meant; Mnemarr commits it as a merge and pushes it. The same services as the REST API, under the same permissions.
/// </summary>
[McpServerToolType]
public sealed class ConflictTools
{
    private readonly SourceCatalog _catalog;
    private readonly SourceConflicts _conflicts;
    private readonly McpCallers _callers;

    public ConflictTools(SourceCatalog catalog, SourceConflicts conflicts, McpCallers callers)
    {
        _catalog = catalog;
        _conflicts = conflicts;
        _callers = callers;
    }

    [McpServerTool(Name = "get_conflicts", Title = "Read the conflicts of a Git source", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = true)]
    [McpAccess(Permissions.NotesRead)]
    [Description("The notes that stop a Git source from being merged with its remote branch: the file was changed on both sides (for example on the person's computer and here). For each, its three versions: base (as it was), ours (as this checkout has it) and theirs (as the remote has it); a side that has no such file is null, and a file that is not a note, not text or too large is marked byHand (its versions are not shown) and cannot be settled here. The answer has the remote commit to send back with resolve_conflicts. An empty list means a sync merges the source by itself.")]
    public async Task<object> GetConflicts([Description("A source name.")] string source, CancellationToken cancellationToken)
    {
        var caller = _callers.Current;
        return await NoteTools.RejectAsync(async () =>
        {
            var conflicts = await _conflicts.ReadAsync(caller.Scope, McpSources.IdOf(_catalog, source, caller.Scope), cancellationToken);
            return (object)new { remote = conflicts.Remote, files = conflicts.Files.Select(file => new { path = file.Path, byHand = file.ByHand, @base = file.Base, ours = file.Ours, theirs = file.Theirs }).ToList() };
        });
    }

    [McpServerTool(Name = "resolve_conflicts", Title = "Settle the conflicts of a Git source", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [McpAccess(Permissions.NotesWrite, Writes = true)]
    [Description("Settles every conflict of a Git source in one merge commit that is pushed: give the remote commit that get_conflicts returned and, for each conflicting file, the whole text it must have (the one that keeps what both sides meant), or remove=true to delete it. Refused, with nothing changed, if the remote moved since you read the conflicts (read them again), if a file is missing or is not one of the conflicting files, or if the source is not open for writing.")]
    public async Task<object> ResolveConflicts(
        [Description("A source name (it must be open for writing).")] string source,
        [Description("The remote commit that get_conflicts returned.")] string remote,
        [Description("Every conflicting file: path, and content (its whole text) or remove=true.")] McpResolvedFile[] files,
        CancellationToken cancellationToken)
    {
        var caller = _callers.Current;
        return await NoteTools.RejectAsync(async () =>
        {
            var report = await _conflicts.ResolveAsync(new NoteActor(caller.Scope, caller.Name), McpSources.IdOf(_catalog, source, caller.Scope), remote, [.. files.Select(file => new ResolvedFile(file.Path, file.Content, file.Remove))], cancellationToken);
            return (object)new { head = report.Head, git = new { pushed = report.Git.Pushed, error = report.Git.Error } };
        });
    }
}
