using System.Text;
using LibGit2Sharp;
using LibGit2Sharp.Handlers;
using Mnemarr.Core.Indexing;

namespace Mnemarr.Core.Git;

/// <summary>
/// <see cref="IGitEngine"/> over libgit2 (LibGit2Sharp, ADR 0022): in the process, with no <c>git</c> binary and no shell, so that nothing a
/// repository holds can be run (libgit2 runs no hook) and the image stays what it is. HTTPS with a token; no SSH.
/// </summary>
public sealed class LibGit2Engine : IGitEngine
{
    private const string Remote = "origin";

    /// <summary>A file larger than this is not shown nor settled as text: it is left to a person with the repository (a note is at most 2 MB, ADR 0023).</summary>
    private const long MaxTextBytes = 2 * 1024 * 1024;

    /// <summary>What is written is valid text, or nothing is: a lone surrogate is refused, not turned into a replacement character.</summary>
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public GitSyncResult Sync(string url, string? branch, string folder, GitSecret? secret, GitAuthor? mergeAs, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return Repository.IsValid(folder) ? Update(url, branch, folder, secret, mergeAs, cancellationToken) : Clone(url, branch, folder, secret, cancellationToken);
        }
        catch (LibGit2SharpException ex)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new GitSyncException(CodeOf(ex), "The repository could not be synchronised.", ex);
        }
    }

    private static GitSyncResult Clone(string url, string? branch, string folder, GitSecret? secret, CancellationToken cancellationToken)
    {
        var created = !Directory.Exists(folder);
        if (!created && Directory.EnumerateFileSystemEntries(folder).Any())
        {
            throw new GitSyncException(GitFailure.FolderNotEmpty, "The folder of the source is not empty and is not a checkout: Mnemarr does not clone over what is there.");
        }

        Directory.CreateDirectory(folder);
        try
        {
            var options = new CloneOptions { BranchName = branch };
            Configure(options.FetchOptions, url, secret, cancellationToken);
            Repository.Clone(url, folder, options);
        }
        catch
        {
            // A clone that failed leaves nothing behind: the next one starts from an empty folder.
            Clean(folder, created);
            throw;
        }

        using var repository = new Repository(folder);
        return new GitSyncResult(GitSyncAction.Cloned, Tip(repository));
    }

    private static GitSyncResult Update(string url, string? branch, string folder, GitSecret? secret, GitAuthor? mergeAs, CancellationToken cancellationToken)
    {
        using var repository = new Repository(folder);
        if (!SameRepository(repository.Network.Remotes[Remote]?.Url, url))
        {
            throw new GitSyncException(GitFailure.DifferentRepository, "The folder of the source is the checkout of another repository.");
        }

        var options = new FetchOptions();
        Configure(options, url, secret, cancellationToken);
        Commands.Fetch(repository, Remote, [], options, null);

        var name = branch ?? repository.Head.FriendlyName;
        var remote = repository.Branches[$"{Remote}/{name}"]?.Tip ?? throw new GitSyncException(GitFailure.BranchNotFound, "The branch is not in the repository.");
        var switched = repository.Head.FriendlyName != name;
        if (switched)
        {
            // The source asks for another branch than the one that is checked out: move to it (a clean checkout only), then bring it up to date.
            SwitchTo(repository, name, remote);
        }

        var local = repository.Head.Tip;
        if (local is null || local.Id == remote.Id)
        {
            return new GitSyncResult(switched ? GitSyncAction.Updated : GitSyncAction.UpToDate, Tip(repository));
        }

        var common = repository.ObjectDatabase.FindMergeBase(local, remote);
        if (common?.Id == remote.Id)
        {
            // The checkout is ahead of the remote (a commit that was not pushed): nothing to bring in, and nothing to lose.
            return new GitSyncResult(GitSyncAction.UpToDate, Tip(repository));
        }

        if (common?.Id != local.Id)
        {
            return mergeAs is null
                ? throw new GitSyncException(GitFailure.Diverged, "The checkout and the remote branch have diverged: nothing was changed.")
                : Merge(repository, local, remote, name, mergeAs);
        }

        if (repository.RetrieveStatus(new StatusOptions()).IsDirty)
        {
            throw new GitSyncException(GitFailure.LocalChanges, "The checkout has changes that are not committed: nothing was changed.");
        }

        // A fast-forward: the working tree and the branch move to the remote commit; nothing is discarded, as the checkout is clean and is behind.
        repository.Reset(ResetMode.Hard, remote);
        return new GitSyncResult(GitSyncAction.Updated, Tip(repository));
    }

    /// <summary>
    /// Both sides have commits the other lacks (ADR 0054): they are merged when no file was changed on both sides, in one commit with the two parents; otherwise nothing is
    /// touched. The merge is made in memory first, so that a checkout that cannot take it is left exactly as it was. Never forced: the branch only moves forward.
    /// </summary>
    private static GitSyncResult Merge(Repository repository, Commit local, Commit remote, string name, GitAuthor author)
    {
        if (repository.RetrieveStatus(new StatusOptions()).IsDirty)
        {
            throw new GitSyncException(GitFailure.LocalChanges, "The checkout has changes that are not committed: nothing was changed.");
        }

        var merged = repository.ObjectDatabase.MergeCommits(local, remote, new MergeTreeOptions { FailOnConflict = false });
        if (merged.Status != MergeTreeStatus.Succeeded)
        {
            throw new GitSyncException(GitFailure.MergeConflict, "The checkout and the remote branch changed the same files: nothing was changed.");
        }

        var signature = new Signature(author.Name, author.Email, DateTimeOffset.UtcNow);
        var commit = repository.ObjectDatabase.CreateCommit(signature, signature, $"Merge {Remote}/{name} into {name}", merged.Tree, [local, remote], prettifyMessage: false);
        repository.Reset(ResetMode.Hard, commit);
        return new GitSyncResult(GitSyncAction.Merged, Tip(repository));
    }

    public GitConflicts Conflicts(string url, string? branch, string folder, GitSecret? secret, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var repository = new Repository(folder);
            var (local, remote) = Fetched(repository, url, branch, secret, cancellationToken);
            if (!Diverged(repository, local, remote))
            {
                return new GitConflicts(remote.Sha, []);
            }

            var merged = repository.ObjectDatabase.MergeCommits(local, remote, new MergeTreeOptions { FailOnConflict = false });
            return new GitConflicts(remote.Sha, [.. merged.Conflicts.Select(conflict => Describe(repository, conflict))]);
        }
        catch (LibGit2SharpException ex)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new GitSyncException(CodeOf(ex), "The repository could not be read.", ex);
        }
    }

    public GitSyncResult Resolve(string url, string? branch, string folder, GitSecret? secret, GitResolution resolution, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var repository = new Repository(folder);
            var (local, remote) = Fetched(repository, url, branch, secret, cancellationToken);
            if (!string.Equals(remote.Sha, resolution.ExpectedRemote, StringComparison.OrdinalIgnoreCase))
            {
                throw new GitSyncException(GitFailure.RemoteMoved, "The remote branch moved since the files were read: read them again.");
            }

            var name = branch ?? repository.Head.FriendlyName;
            if (repository.Head.FriendlyName != name || repository.RetrieveStatus(new StatusOptions()).IsDirty)
            {
                throw new GitSyncException(GitFailure.LocalChanges, "The checkout is not on the branch of the source, or has changes that are not committed: nothing was changed.");
            }

            if (!Diverged(repository, local, remote))
            {
                throw new GitSyncException(GitFailure.NoConflict, "The checkout and the remote branch have not diverged: nothing to settle.");
            }

            var conflicts = repository.ObjectDatabase.MergeCommits(local, remote, new MergeTreeOptions { FailOnConflict = false }).Conflicts.Select(conflict => Describe(repository, conflict)).ToList();
            if (conflicts.Count == 0 || conflicts.Any(file => file.ByHand) || !conflicts.Select(file => file.Path).ToHashSet(StringComparer.Ordinal).SetEquals(resolution.Files.Keys))
            {
                // A merge that goes through by itself is a sync's business; a file that is not text, or a file that was not named, is not to be guessed.
                throw new GitSyncException(GitFailure.MergeConflict, "The files given are not the files that stop the merge.");
            }

            return Settle(repository, local, remote, resolution);
        }
        catch (LibGit2SharpException ex)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new GitSyncException(CodeOf(ex), "The merge could not be completed.", ex);
        }
    }

    /// <summary>Merges for real in the checkout, puts the person's text in each file that stops it, and commits with both parents. Whatever goes wrong puts the checkout back where it was.</summary>
    private static GitSyncResult Settle(Repository repository, Commit local, Commit remote, GitResolution resolution)
    {
        var signature = new Signature(resolution.Author.Name, resolution.Author.Email, DateTimeOffset.UtcNow);
        try
        {
            repository.Merge(remote, signature, new MergeOptions { FastForwardStrategy = FastForwardStrategy.NoFastForward, CommitOnSuccess = false });
            foreach (var (path, content) in resolution.Files)
            {
                var full = Path.Combine(repository.Info.WorkingDirectory, path);
                if (content is null)
                {
                    File.Delete(full);
                    Commands.Remove(repository, path, removeFromWorkingDirectory: false);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, content, Utf8);
                Commands.Stage(repository, path);
            }

            if (repository.Index.Conflicts.Any())
            {
                throw new GitSyncException(GitFailure.MergeConflict, "A file still has a conflict: nothing was changed.");
            }

            repository.Commit(resolution.Message, signature, signature);
            return new GitSyncResult(GitSyncAction.Merged, Tip(repository));
        }
        catch (EncoderFallbackException)
        {
            repository.Reset(ResetMode.Hard, local);
            throw new GitSyncException(GitFailure.MergeConflict, "A text given is not valid Unicode: nothing was changed.");
        }
        catch
        {
            repository.Reset(ResetMode.Hard, local);
            throw;
        }
    }

    private static (Commit Local, Commit Remote) Fetched(Repository repository, string url, string? branch, GitSecret? secret, CancellationToken cancellationToken)
    {
        if (!SameRepository(repository.Network.Remotes[Remote]?.Url, url))
        {
            throw new GitSyncException(GitFailure.DifferentRepository, "The folder of the source is the checkout of another repository.");
        }

        var options = new FetchOptions();
        Configure(options, url, secret, cancellationToken);
        Commands.Fetch(repository, Remote, [], options, null);
        var name = branch ?? repository.Head.FriendlyName;
        var remote = repository.Branches[$"{Remote}/{name}"]?.Tip ?? throw new GitSyncException(GitFailure.BranchNotFound, "The branch is not in the repository.");
        var local = repository.Branches[name]?.Tip ?? throw new GitSyncException(GitFailure.BranchNotFound, "The branch is not in the checkout.");
        return (local, remote);
    }

    /// <summary>Both sides have commits the other lacks.</summary>
    private static bool Diverged(Repository repository, Commit local, Commit remote)
    {
        var common = repository.ObjectDatabase.FindMergeBase(local, remote)?.Id;
        return common != local.Id && common != remote.Id;
    }

    private static GitConflictFile Describe(Repository repository, Conflict conflict)
    {
        var path = (conflict.Ours ?? conflict.Theirs ?? conflict.Ancestor).Path;
        var versions = new[] { conflict.Ancestor, conflict.Ours, conflict.Theirs }.Select(entry => entry is null ? null : repository.Lookup<Blob>(entry.Id)).ToList();
        if (!IsNote(path) || versions.Any(blob => blob is not null && (blob.IsBinary || blob.Size > MaxTextBytes)))
        {
            // What is not a note, or not text, is not shown and not settled here: it is left to a person with the repository.
            return new GitConflictFile(path, null, null, null, ByHand: true);
        }

        return new GitConflictFile(path, versions[0]?.GetContentText(), versions[1]?.GetContentText(), versions[2]?.GetContentText(), ByHand: false);
    }

    /// <summary>A note is a visible Markdown file inside the repository, as everywhere else (ADR 0023 §2): plain names, none hidden, with a Markdown extension.</summary>
    private static bool IsNote(string path) =>
        MarkdownNotes.MarkdownExtensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) && path.Split('/').All(part => part.Length > 0 && !part.StartsWith('.'));

    public string? Commit(string folder, IReadOnlyCollection<string> paths, string message, GitAuthor author)
    {
        using var repository = new Repository(folder);
        // The commit holds what this change touched and nothing else: what was already staged in the checkout (by hand) is put back, not committed.
        if (repository.Head.Tip is not null)
        {
            repository.Reset(ResetMode.Mixed, repository.Head.Tip);
        }

        foreach (var path in paths)
        {
            Commands.Stage(repository, path);
        }

        const FileStatus staged = FileStatus.NewInIndex | FileStatus.ModifiedInIndex | FileStatus.DeletedFromIndex | FileStatus.RenamedInIndex | FileStatus.TypeChangeInIndex;
        if (!repository.RetrieveStatus(new StatusOptions()).Any(entry => (entry.State & staged) != 0))
        {
            return null;
        }

        var signature = new Signature(author.Name, author.Email, DateTimeOffset.UtcNow);
        return repository.Commit(message, signature, signature).Sha;
    }

    public void Push(string url, string? branch, string folder, GitSecret? secret, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var repository = new Repository(folder);
            if (!SameRepository(repository.Network.Remotes[Remote]?.Url, url))
            {
                // The source was pointed at another repository since the checkout was made: what was written for this one does not go to that one.
                throw new GitSyncException(GitFailure.DifferentRepository, "The checkout belongs to another repository: nothing was pushed.");
            }

            var name = branch ?? repository.Head.FriendlyName;
            var local = repository.Branches[name]?.Tip ?? throw new GitSyncException(GitFailure.BranchNotFound, "The branch is not in the checkout.");
            var remote = repository.Branches[$"{Remote}/{name}"]?.Tip;
            if (remote is not null && (local.Id == remote.Id || repository.ObjectDatabase.FindMergeBase(local, remote)?.Id != remote.Id))
            {
                // Nothing ahead, or the remote has moved on (diverged): a fast-forward is the only push, and that one is not.
                if (local.Id != remote.Id)
                {
                    throw new GitSyncException(GitFailure.Diverged, "The checkout and the remote branch have diverged: nothing was pushed.");
                }

                return;
            }

            string? refused = null;
            // A host that accepts the connection and then stalls must not hold the caller (and the lock of the source) for ever: libgit2 stops when a callback says no.
            var options = new PushOptions
            {
                OnPushStatusError = error => refused = error.Message,
                OnPushTransferProgress = (_, _, _) => !cancellationToken.IsCancellationRequested,
                OnPackBuilderProgress = (_, _, _) => !cancellationToken.IsCancellationRequested,
            };
            if (secret is not null)
            {
                options.CredentialsProvider = OfferOnce(url, secret);
            }

            repository.Network.Push(repository.Network.Remotes[Remote], $"refs/heads/{name}:refs/heads/{name}", options);
            if (refused is not null)
            {
                throw new GitSyncException(GitFailure.PushRejected, "The host refused the push.");
            }
        }
        catch (LibGit2SharpException ex)
        {
            throw new GitSyncException(CodeOf(ex), "The push could not be done.", ex);
        }
    }

    private static void SwitchTo(Repository repository, string name, Commit remote)
    {
        if (repository.RetrieveStatus(new StatusOptions()).IsDirty)
        {
            throw new GitSyncException(GitFailure.LocalChanges, "The checkout has changes that are not committed: nothing was changed.");
        }

        Commands.Checkout(repository, repository.Branches[name] ?? repository.CreateBranch(name, remote));
    }

    private static void Configure(FetchOptions options, string url, GitSecret? secret, CancellationToken cancellationToken)
    {
        options.OnTransferProgress = _ => !cancellationToken.IsCancellationRequested;
        if (secret is null)
        {
            return;
        }

        options.CredentialsProvider = OfferOnce(url, secret);
    }

    /// <summary>The token goes to the address of the repository, and is offered once: a second request means it was refused, and must not be retried.</summary>
    internal static CredentialsHandler OfferOnce(string url, GitSecret secret)
    {
        var attempts = 0;
        return (requested, _, _) =>
            ++attempts == 1 && string.Equals(requested, url, StringComparison.OrdinalIgnoreCase)
                ? new UsernamePasswordCredentials { Username = secret.Username, Password = secret.Token }
                : throw new GitSyncException(GitFailure.AuthFailed, "The credential was refused.");
    }

    private static string Tip(Repository repository) => repository.Head.Tip?.Sha ?? string.Empty;

    private static bool SameRepository(string? existing, string url) =>
        existing is not null && string.Equals(existing.TrimEnd('/'), url.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    private static void Clean(string folder, bool created)
    {
        try
        {
            if (created)
            {
                Directory.Delete(folder, recursive: true);
                return;
            }

            foreach (var entry in Directory.EnumerateFileSystemEntries(folder))
            {
                if (Directory.Exists(entry))
                {
                    Directory.Delete(entry, recursive: true);
                }
                else
                {
                    File.Delete(entry);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // What could not be removed is reported by the next sync (the folder is not empty): the first failure is the one to say.
        }
    }

    /// <summary>The code of a failure of libgit2, from what it says: it has no codes of its own for these, and the message is never shown.</summary>
    internal static string CodeOf(LibGit2SharpException exception)
    {
        var message = exception.Message.ToLowerInvariant();
        if (message.Contains("authentication", StringComparison.Ordinal) || message.Contains("credential", StringComparison.Ordinal) || message.Contains("401", StringComparison.Ordinal) || message.Contains("403", StringComparison.Ordinal) || message.Contains("unauthorized", StringComparison.Ordinal))
        {
            return GitFailure.AuthFailed;
        }

        if (message.Contains("cannot push", StringComparison.Ordinal) || message.Contains("non-fast-forward", StringComparison.Ordinal) || message.Contains("not present locally", StringComparison.Ordinal))
        {
            return GitFailure.PushRejected;
        }

        if (message.Contains("remote branch", StringComparison.Ordinal) || (message.Contains("reference", StringComparison.Ordinal) && message.Contains("not found", StringComparison.Ordinal)))
        {
            return GitFailure.BranchNotFound;
        }

        if (message.Contains("404", StringComparison.Ordinal) || message.Contains("not found", StringComparison.Ordinal) || message.Contains("repository does not exist", StringComparison.Ordinal))
        {
            return GitFailure.RepositoryNotFound;
        }

        return message.Contains("resolve", StringComparison.Ordinal) || message.Contains("connect", StringComparison.Ordinal) || message.Contains("timed out", StringComparison.Ordinal) || message.Contains("ssl", StringComparison.Ordinal)
            || message.Contains("certificate", StringComparison.Ordinal) || message.Contains("network", StringComparison.Ordinal)
            ? GitFailure.Unreachable
            : GitFailure.Failed;
    }
}
