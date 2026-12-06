using System.Text;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Audit;
using Mnemarr.Core.Git;
using Mnemarr.Core.Indexing;
using Mnemarr.Core.Sources;

namespace Mnemarr.Core.Notes;

/// <summary>A file that the person (or the assistant) settled: the whole text it must have, or the order to remove it. Exactly one of the two.</summary>
public sealed record ResolvedFile(string Path, string? Content, bool Remove = false);

/// <summary>
/// The conflicts of a Git source (ADR 0054): when the checkout and the remote branch both changed a file, a sync cannot merge them by itself. This reads the three versions of each such file
/// and settles them in one merge commit. The REST API and the MCP tools are thin layers over it, under the permissions of the notes (reading them needs <c>notes.read</c>, settling them <c>notes.write</c>).
/// </summary>
public sealed class SourceConflicts
{
    private readonly SourceCatalog _catalog;
    private readonly SourceSync _sync;
    private readonly IAuditLog _audit;

    public SourceConflicts(SourceCatalog catalog, SourceSync sync, IAuditLog audit)
    {
        _catalog = catalog;
        _sync = sync;
        _audit = audit;
    }

    /// <summary>The files that stop the merge of a source, in their three versions; none when it merges, or has not diverged.</summary>
    public async Task<GitConflicts> ReadAsync(SourceScope scope, Guid sourceId, CancellationToken cancellationToken) =>
        await _sync.ConflictsAsync(_catalog.Get(sourceId, scope), cancellationToken);

    /// <summary>
    /// Settles the conflicts: <paramref name="remote"/> is the commit the files were read at, and <paramref name="files"/> names every file that stops the merge, once. Nothing is changed when the remote moved since,
    /// when a file is missing or is not one of those that stop the merge, or when the source is not open for writing.
    /// </summary>
    public async Task<ResolveReport> ResolveAsync(NoteActor actor, Guid sourceId, string remote, IReadOnlyList<ResolvedFile> files, CancellationToken cancellationToken)
    {
        var source = _catalog.Get(sourceId, actor.Scope);
        var rights = NoteRights.Evaluate(source.Kind, source.Mode, mayWriteNotes: true);
        if (!rights.CanWrite)
        {
            throw new RejectedException(Problem.Forbidden, rights.Refusal);
        }

        var resolutions = Check(remote, files);
        var report = await _sync.ResolveAsync(source, remote, resolutions, actor.Name, cancellationToken);
        _audit.Append(actor.Name, "source.conflicts-settled", source.Name, string.Join(", ", resolutions.Keys));
        return report;
    }

    /// <summary>A text is valid Unicode, holds no NUL character and is at most 2 MB (in bytes, as the file will be), so that what is refused is said before anything is touched.</summary>
    private static void CheckText(string content)
    {
        long bytes;
        try
        {
            bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetByteCount(content);
        }
        catch (EncoderFallbackException)
        {
            throw new RejectedException(Problem.Invalid, "A text given is not valid Unicode (a lone surrogate): nothing was changed.");
        }

        if (content.Contains('\0', StringComparison.Ordinal) || bytes > MarkdownFileScanner.MaxFileBytes)
        {
            throw new RejectedException(Problem.Invalid, "A note is text, at most 2 MB, and holds no NUL character.");
        }
    }

    private static Dictionary<string, string?> Check(string remote, IReadOnlyList<ResolvedFile> files)
    {
        if (string.IsNullOrWhiteSpace(remote))
        {
            throw new RejectedException(Problem.Invalid, "Give the remote commit the conflicts were read at.");
        }

        if (files.Count == 0)
        {
            throw new RejectedException(Problem.Invalid, "Give the text of each file that stops the merge.");
        }

        var resolutions = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            if (file.Remove == (file.Content is not null))
            {
                throw new RejectedException(Problem.Invalid, "Each file has either its whole text or the order to remove it.");
            }

            if (file.Content is not null)
            {
                CheckText(file.Content);
            }

            if (!resolutions.TryAdd(file.Path, file.Content))
            {
                throw new RejectedException(Problem.Invalid, "A file is given twice.");
            }
        }

        return resolutions;
    }
}
