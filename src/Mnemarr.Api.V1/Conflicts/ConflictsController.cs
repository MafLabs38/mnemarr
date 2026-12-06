using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Mnemarr.Api.V1.Notes;
using Mnemarr.Api.V1.Security;
using Mnemarr.Api.V1.Sources;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Git;
using Mnemarr.Core.Notes;

namespace Mnemarr.Api.V1.Conflicts;

/// <summary>One file that both the checkout and the remote branch changed, in its three versions (null where a side has no such file); a file that is <c>byHand</c> (not a note, not text, or too large) cannot be settled here.</summary>
public sealed record ConflictFileResource(string Path, bool ByHand, string? Base, string? Ours, string? Theirs)
{
    public static ConflictFileResource From(GitConflictFile file) => new(file.Path, file.ByHand, file.Base, file.Ours, file.Theirs);
}

/// <summary>The files that stop a merge, and the remote commit they were read at (to send back with the resolution).</summary>
public sealed record ConflictsResource(string Remote, IReadOnlyList<ConflictFileResource> Files)
{
    public static ConflictsResource From(GitConflicts conflicts) => new(conflicts.Remote, [.. conflicts.Files.Select(ConflictFileResource.From)]);
}

/// <summary>The text a file must have once settled, or the order to remove it (exactly one of the two).</summary>
public sealed record ResolvedFileRequest(string Path, string? Content = null, bool Remove = false);

/// <summary>The remote commit the conflicts were read at, and every file that stops the merge, settled.</summary>
public sealed record ResolveConflictsRequest(string Remote, IReadOnlyList<ResolvedFileRequest> Files);

/// <summary>What settling did: the commit the checkout is at, what became of the push, and what reading the merged notes found.</summary>
public sealed record ResolveResultResource(string Head, GitPublishResource Git, IndexReportResource? Index)
{
    public static ResolveResultResource From(ResolveReport report) =>
        new(report.Head, GitPublishResource.From(report.Git)!, report.Index is null ? null : IndexReportResource.From(report.Index));
}

/// <summary>
/// The conflicts of a Git source (ADR 0054): read in their three versions, then settled in one merge commit. A sync merges what it can; this is for the files that both sides changed. Under the permissions of the
/// notes (the files are notes), within the sources the caller may touch.
/// </summary>
[ApiController]
[Route("api/v1/sources/{sourceId:guid}/conflicts")]
public sealed class ConflictsController : ControllerBase
{
    private readonly SourceConflicts _conflicts;

    public ConflictsController(SourceConflicts conflicts)
    {
        _conflicts = conflicts;
    }

    /// <summary>The files that stop the checkout and the remote branch from being merged (none when they merge by themselves, or have not diverged). Reads the remote; changes nothing.</summary>
    [HttpGet]
    [Authorize(Policy = Permissions.NotesRead)]
    public async Task<ConflictsResource> Get(Guid sourceId, CancellationToken cancellationToken) =>
        ConflictsResource.From(await _conflicts.ReadAsync(User.Scope(), sourceId, cancellationToken));

    /// <summary>Settles the conflicts: one merge commit with the two parents, pushed as a fast-forward. Refused (409) when the remote moved since, or when the files given are not those that stop the merge.</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.NotesWrite)]
    public async Task<ResolveResultResource> Resolve(Guid sourceId, ResolveConflictsRequest request, CancellationToken cancellationToken) =>
        ResolveResultResource.From(await _conflicts.ResolveAsync(new NoteActor(User.Scope(), User.ActorName()), sourceId, request.Remote, [.. request.Files.Select(file => new ResolvedFile(file.Path, file.Content, file.Remove))], cancellationToken));
}
