namespace Mnemarr.Core.Git;

/// <summary>What a sync did.</summary>
public enum GitSyncAction
{
    /// <summary>The repository was not there: it was cloned.</summary>
    Cloned,

    /// <summary>New commits were brought in (a fast-forward).</summary>
    Updated,

    /// <summary>The checkout and the remote branch had both moved: the remote's commits were merged with the checkout's (ADR 0054), in a commit of their own.</summary>
    Merged,

    /// <summary>There was nothing new.</summary>
    UpToDate,
}

/// <summary>What a sync did and where the checkout is now: the commit its branch points at.</summary>
public sealed record GitSyncResult(GitSyncAction Action, string Head);

/// <summary>Why a sync failed, as a stable code that gives no address, no path and no token (shown on the source, and by readiness).</summary>
public static class GitFailure
{
    public const string AuthFailed = "auth-failed";
    public const string RepositoryNotFound = "repository-not-found";
    public const string Unreachable = "unreachable";
    public const string BranchNotFound = "branch-not-found";
    public const string Diverged = "diverged";
    public const string MergeConflict = "merge-conflict";
    public const string RemoteMoved = "remote-moved";
    public const string NoConflict = "no-conflict";
    public const string LocalChanges = "local-changes";
    public const string FolderNotEmpty = "folder-not-empty";
    public const string DifferentRepository = "different-repository";
    public const string CredentialMissing = "credential-missing";
    public const string OutsideRoots = "outside-roots";
    public const string HostNotAllowed = "host-not-allowed";
    public const string PushRejected = "push-rejected";
    public const string Failed = "sync-failed";
}

/// <summary>A sync that could not be done, with its code (<see cref="GitFailure"/>).</summary>
public sealed class GitSyncException : Exception
{
    public GitSyncException(string code, string message, Exception? inner = null)
        : base(message, inner)
    {
        Code = code;
    }

    public string Code { get; }
}

/// <summary>One file that both sides changed, in the three versions a person needs to settle it: as it was (<c>Base</c>), as the checkout has it (<c>Ours</c>) and as the remote has it (<c>Theirs</c>). A side that has no such file (added, or removed) is null. A file that is not a note (a visible <c>.md</c> file), not text or too large is <c>ByHand</c>: its versions are not shown, it cannot be settled here, and the merge is left to a person with the repository (Mnemarr itself only ever writes notes).</summary>
public sealed record GitConflictFile(string Path, string? Base, string? Ours, string? Theirs, bool ByHand);

/// <summary>How the conflicts are settled: the remote commit the files were read at, the whole text of each file (null removes it), the message of the merge commit and who it is by.</summary>
public sealed record GitResolution(string ExpectedRemote, IReadOnlyDictionary<string, string?> Files, string Message, GitAuthor Author);

/// <summary>What stops a merge: the remote commit that the files were compared with (to send back with the resolution, so that a remote that moved since is noticed) and the files.</summary>
public sealed record GitConflicts(string Remote, IReadOnlyList<GitConflictFile> Files);

/// <summary>Who a commit is by: the account that wrote the note, with an address that is not a person's.</summary>
public sealed record GitAuthor(string Name, string Email);

/// <summary>
/// Brings the checkout of a Git repository up to date: clones it into an empty folder, or fast-forwards it. Never forces: a checkout that has
/// diverged, or has changes, is reported and left as it is (D-35). The credential is sent to the host of the repository only.
/// </summary>
public interface IGitEngine
{
    /// <summary>
    /// Commits the given paths (a changed, added or removed file) and nothing else of what the folder holds: whatever else is there is not
    /// this commit's business. Returns the commit, or null when there was nothing to commit.
    /// </summary>
    string? Commit(string folder, IReadOnlyCollection<string> paths, string message, GitAuthor author);

    /// <summary>Pushes the branch to the remote when it is ahead of it (a fast-forward on the remote: never forced); nothing when it is not.</summary>
    /// <exception cref="GitSyncException">The push could not be done: see <see cref="GitFailure"/>.</exception>
    void Push(string url, string? branch, string folder, GitSecret? secret, CancellationToken cancellationToken);

    /// <summary>
    /// Clones the repository or brings the checkout up to date: a fast-forward, or, when both sides have commits the other lacks and <paramref name="mergeAs"/> is given, a merge
    /// (ADR 0054) that is made only if no file was changed on both sides; otherwise nothing is touched and the failure is <see cref="GitFailure.MergeConflict"/>. Without
    /// <paramref name="mergeAs"/> (a source nobody writes) a divergence is <see cref="GitFailure.Diverged"/>, as before. Never forces.
    /// </summary>
    /// <exception cref="GitSyncException">The sync could not be done: see <see cref="GitFailure"/>.</exception>
    GitSyncResult Sync(string url, string? branch, string folder, GitSecret? secret, GitAuthor? mergeAs, CancellationToken cancellationToken);

    /// <summary>The files that stop the checkout and the remote branch from being merged, in their three versions; none when they merge (or have not diverged). Fetches, changes nothing else.</summary>
    /// <exception cref="GitSyncException">The remote could not be read: see <see cref="GitFailure"/>.</exception>
    GitConflicts Conflicts(string url, string? branch, string folder, GitSecret? secret, CancellationToken cancellationToken);

    /// <summary>
    /// Merges the remote branch into the checkout with the text the caller gives for each file that stops it (null removes the file): one merge commit with the two parents, never a forced change. Refused,
    /// with nothing changed, when the remote is no longer at the remote commit of the resolution (<see cref="GitFailure.RemoteMoved"/>), when a file that stops the merge has no resolution (<see cref="GitFailure.MergeConflict"/>)
    /// or when the branches have not diverged (<see cref="GitFailure.NoConflict"/>).
    /// </summary>
    GitSyncResult Resolve(string url, string? branch, string folder, GitSecret? secret, GitResolution resolution, CancellationToken cancellationToken);
}
