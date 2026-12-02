using System.ComponentModel;
using Mnemarr.Core;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Git;
using Mnemarr.Core.Indexing;
using Mnemarr.Core.Notes;
using Mnemarr.Core.Sources;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Mnemarr.Api.V1.Mcp;

/// <summary>
/// The tools of the notes (F-MCP-01, ADR 0023, ADR 0050): the same services as the REST API, under the same permissions and the same scope of the caller's key, so that an assistant can do nothing there that the API would
/// refuse. Reading and searching need the permissions that say so; the tools that write need <c>notes.write</c> and are offered only when the operator turned them on (<see cref="Core.Configuration.McpOptions.WriteTools"/>).
/// The names of the arguments are the contract of the tools since the first version (snake case): they are not renamed.
/// </summary>
[McpServerToolType]
public sealed class NoteTools
{
    private const int MaxListed = 200;

    private readonly SourceCatalog _catalog;
    private readonly NoteSearch _search;
    private readonly NoteReader _reader;
    private readonly NoteWriter _writer;
    private readonly McpCallers _callers;

    public NoteTools(SourceCatalog catalog, NoteSearch search, NoteReader reader, NoteWriter writer, McpCallers callers)
    {
        _catalog = catalog;
        _search = search;
        _reader = reader;
        _writer = writer;
        _callers = callers;
    }

    [McpServerTool(Name = "list_sources", Title = "Sources", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [McpAccess(Permissions.NotesRead)]
    [Description("The sources of notes you may use: their name, kind, whether notes can be written in them, and how many notes they hold.")]
    public object ListSources()
    {
        var caller = _callers.Current;
        return _catalog.List(caller.Scope).Select(source => new { name = source.Name, kind = source.Kind.ToString(), writable = NoteRights.Evaluate(source.Kind, source.Mode, caller.Has(Permissions.NotesWrite)).CanWrite, notes = _search.Counts(source.Id).Notes }).ToList();
    }

    [McpServerTool(Name = "search", Title = "Search the notes", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [McpAccess(Permissions.Search)]
    [Description("Searches the notes by words and, when the host has the model, by meaning (the question may use other words than the note; the best matches first, each with the kind of its source and how it matched: keywords, meaning or both). A hit of kind Memory is a consolidated note (what was decided and learned, short and dated, with the conversations it came from); a hit of kind Conversations is the raw record. Start from Memory, go down to Conversations for a detail or to check. Optionally within one source or some topics (the first folder of a note), leaving topics out; one note gives at most per_note hits.")]
    public object Search(
        [Description("The words to look for.")] string query,
        [Description("A source name.")] string? source = null,
        [Description("A topic: the first folder of a note. Several, separated by commas: a note of any one of them.")] string? topic = null,
        [Description("A topic to leave out (several, separated by commas).")] string? exclude_topic = null,
        [Description("At most this many hits from one note (1 to 50, default 3): a long conversation does not fill the answer.")] int? per_note = null,
        [Description("At most this many hits (1 to 25, default 10).")] int? limit = null)
    {
        var scope = _callers.Current.Scope;
        return Reject(() =>
        {
            Guid? sourceId = source is null ? null : McpSources.IdOf(_catalog, source, scope);
            var kinds = _catalog.List(scope).ToDictionary(known => known.Id, known => known.Kind.ToString());
            var request = new SearchRequest(query, sourceId, Limit: Math.Clamp(limit ?? 10, 1, 25))
            {
                Topics = Split(topic),
                ExcludeTopics = Split(exclude_topic),
                PerNote = Math.Clamp(per_note ?? SearchRequest.DefaultPerNote, 1, SearchRequest.MaxLimit),
            };
            return (object)_search.Search(request, scope)
                .Select(hit => new { source = hit.SourceName, kind = kinds.GetValueOrDefault(hit.SourceId, string.Empty), path = hit.Path, title = hit.Title, heading = hit.Heading, snippet = hit.Snippet, match = hit.Match }).ToList();
        });
    }

    [McpServerTool(Name = "list_notes", Title = "List notes", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [McpAccess(Permissions.NotesRead)]
    [Description("Lists notes (source, path, title), of one source or carrying one tag.")]
    public object ListNotes([Description("A source name.")] string? source = null, [Description("A tag, without #.")] string? tag = null)
    {
        var scope = _callers.Current.Scope;
        return Reject(() =>
        {
            Guid? sourceId = source is null ? null : McpSources.IdOf(_catalog, source, scope);
            var listing = _reader.List(scope, sourceId, tag);
            return (object)new { total = listing.Total, notes = listing.Notes.Take(MaxListed).Select(note => new { source = note.SourceName, path = note.Path, title = note.Title }).ToList() };
        });
    }

    [McpServerTool(Name = "read_note", Title = "Read a note", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [McpAccess(Permissions.NotesRead)]
    [Description("Reads a note: its text, its tags, the notes that link to it, and its version. A long note (a conversation can be hundreds of thousands of characters) comes in a window of at most 20000 characters: the answer says the total length and where the next window starts. Ask for another window with offset, for the end of the note with tail (the latest of a conversation is at its end), or for the passage around some words with around. A note that came truncated cannot be replaced whole: use append_to_note.")]
    public object ReadNote(
        [Description("A source name.")] string source,
        [Description("The path of the note in its source, such as Topic/Note.md.")] string path,
        [Description("Start at this character (default 0).")] int? offset = null,
        [Description("At most this many characters (1 to 20000, default 20000).")] int? length = null,
        [Description("Read the last characters of the note instead of the first.")] bool? tail = null,
        [Description("Read the passage around the first place where these words appear.")] string? around = null)
    {
        var caller = _callers.Current;
        return Reject(() =>
        {
            var note = _reader.Read(McpSources.IdOf(_catalog, source, caller.Scope), path, caller.Scope, whole: true);
            var window = NoteWindow.Of(note.Raw, offset, length, tail == true, around);
            return (object)new
            {
                source = note.Detail.Note.SourceName,
                path = note.Detail.Note.Path,
                title = note.Detail.Note.Title,
                tags = note.Detail.Tags,
                version = note.Version,
                kind = note.Kind.ToString(),
                writable = NoteRights.Evaluate(note.Kind, note.Mode, caller.Has(Permissions.NotesWrite)).CanWrite,
                content = window.Text,
                totalChars = window.Total,
                offset = window.Offset,
                truncated = window.Truncated,
                nextOffset = window.NextOffset,
                linkedFrom = note.Detail.Backlinks.Select(backlink => new { source = backlink.SourceName, path = backlink.Path }).ToList(),
            };
        });
    }

    [McpServerTool(Name = "list_tags", Title = "List tags", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [McpAccess(Permissions.NotesRead)]
    [Description("The tags of the notes, most used first.")]
    public object ListTags() => _reader.Tags(_callers.Current.Scope);

    [McpServerTool(Name = "create_note", Title = "Create a note", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpAccess(Permissions.NotesWrite, Writes = true, Job = true)]
    [Description("Creates a note. The path ends in .md; folders are created. The text is the whole file, front matter included.")]
    public async Task<object> CreateNote(
        [Description("A source name (it must be open for writing).")] string source,
        [Description("Where the note goes, such as Topic/Note.md.")] string path,
        [Description("The whole text of the note.")] string content,
        CancellationToken cancellationToken)
    {
        var (caller, id) = Write(source);
        return await RejectAsync(async () => (object)await _writer.CreateAsync(new NoteActor(caller.Scope, caller.Name), id, path, content, cancellationToken));
    }

    [McpServerTool(Name = "update_note", Title = "Replace a note", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [McpAccess(Permissions.NotesWrite, Writes = true, Job = true)]
    [Description("Replaces the whole text of a note. Give the version you read: a note that changed since is refused, so that nothing is overwritten.")]
    public async Task<object> UpdateNote(
        [Description("A source name.")] string source,
        [Description("The path of the note.")] string path,
        [Description("The whole new text.")] string content,
        [Description("The version of the note you read.")] string version,
        CancellationToken cancellationToken)
    {
        var (caller, id) = Write(source);
        return await RejectAsync(async () => (object)await _writer.UpdateAsync(new NoteActor(caller.Scope, caller.Name), id, path, content, version, cancellationToken));
    }

    [McpServerTool(Name = "append_to_note", Title = "Add to a note", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpAccess(Permissions.NotesWrite, Writes = true, Job = true)]
    [Description("Adds text at the end of a note, whatever its version: to jot something down without reading the note first.")]
    public async Task<object> AppendToNote(
        [Description("A source name.")] string source,
        [Description("The path of the note.")] string path,
        [Description("The text to add.")] string text,
        CancellationToken cancellationToken)
    {
        var (caller, id) = Write(source);
        return await RejectAsync(async () => (object)await _writer.AppendAsync(new NoteActor(caller.Scope, caller.Name), id, path, text, cancellationToken));
    }

    [McpServerTool(Name = "rename_note", Title = "Move a note", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpAccess(Permissions.NotesWrite, Writes = true, Job = true)]
    [Description("Moves a note, and rewrites the links that lead to it in the notes of the same source.")]
    public async Task<object> RenameNote(
        [Description("A source name.")] string source,
        [Description("The current path.")] string from,
        [Description("The new path.")] string to,
        CancellationToken cancellationToken)
    {
        var (caller, id) = Write(source);
        return await RejectAsync(async () => (object)await _writer.RenameAsync(new NoteActor(caller.Scope, caller.Name), id, from, to, cancellationToken));
    }

    [McpServerTool(Name = "delete_note", Title = "Remove a note", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [McpAccess(Permissions.NotesWrite, Writes = true)]
    [Description("Removes a note (a Git source keeps it in its history; a plain folder keeps it in a hidden trash folder). Give the version you read to be sure it is the note you mean.")]
    public async Task<object> DeleteNote(
        [Description("A source name.")] string source,
        [Description("The path of the note.")] string path,
        CancellationToken cancellationToken,
        [Description("The version you read.")] string? version = null)
    {
        var (caller, id) = Write(source);
        return await RejectAsync(async () => (object)new { removed = true, git = await _writer.DeleteAsync(new NoteActor(caller.Scope, caller.Name), id, path, version, cancellationToken) });
    }

    /// <summary>The caller and the source of a call that writes: a job writes in the memory vault and nowhere else, whatever its token could reach (the model reads what people said, which is not to be trusted).</summary>
    private (McpCaller Caller, Guid Source) Write(string source)
    {
        var caller = _callers.Current;
        var id = Reject(() => McpSources.IdOf(_catalog, source, caller.Scope));
        if (caller.Job && _catalog.Get(id, caller.Scope).Kind != SourceKind.Memory)
        {
            throw new McpException("The consolidation writes in the memory vault only.");
        }

        return (caller, id);
    }

    private static string[] Split(string? topics) => topics is null ? [] : [.. topics.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    /// <summary>A refusal of the services is an answer the assistant can read and act on (the version is old, the source is read-only): it is told as a tool error with its own words.</summary>
    internal static T Reject<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (RejectedException ex)
        {
            throw new McpException(ex.Message, ex);
        }
    }

    internal static async Task<T> RejectAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (RejectedException ex)
        {
            throw new McpException(ex.Message, ex);
        }
    }
}

/// <summary>The source a call names (by name, or by id), among those the caller may touch: one that may not be touched is as absent as one that does not exist.</summary>
internal static class McpSources
{
    internal static Guid IdOf(SourceCatalog catalog, string name, SourceScope scope)
    {
        var sources = catalog.List(scope);
        var found = sources.FirstOrDefault(source => string.Equals(source.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? (Guid.TryParse(name, out var id) ? sources.FirstOrDefault(source => source.Id == id) : null);
        return found?.Id ?? throw new RejectedException(Problem.NotFound, "There is no such source: list_sources says which there are.");
    }
}

/// <summary>The shared refusal handling of the tools: a refusal of the services is an answer the assistant can read.</summary>
internal static class McpTools
{
    internal static T Reject<T>(Func<T> action) => NoteTools.Reject(action);

    internal static Task<T> RejectAsync<T>(Func<Task<T>> action) => NoteTools.RejectAsync(action);
}
