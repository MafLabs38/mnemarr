using System.ComponentModel;
using Mnemarr.Api.V1.Ideas;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Ideas;
using Mnemarr.Core.Notes;
using Mnemarr.Core.Sources;
using ModelContextProtocol.Server;

namespace Mnemarr.Api.V1.Mcp;

/// <summary>
/// The tools of the incubator (ADR 0052): the same service as the REST API under the same permissions. Reading needs <c>notes.read</c>; the tools that write need <c>notes.write</c>, are offered only when the operator turned
/// the writing tools on, and are never offered to a job (the consolidation writes in the memory vault and nowhere else). The ideas vault is the one source of kind Ideas: nothing here names it.
/// </summary>
[McpServerToolType]
public sealed class IdeaTools
{
    private readonly IdeaService _ideas;
    private readonly SourceCatalog _catalog;
    private readonly McpCallers _callers;

    public IdeaTools(IdeaService ideas, SourceCatalog catalog, McpCallers callers)
    {
        _ideas = ideas;
        _catalog = catalog;
        _callers = callers;
    }

    [McpServerTool(Name = "list_ideas", Title = "List the ideas", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [McpAccess(Permissions.NotesRead)]
    [Description("Lists the ideas of the incubator, the latest change first: slug, title, pitch, theme, status, next step, dates and the start of the summary. Statuses: idea, exploring, ready, in-progress, paused, done, dropped; the ones that are done or dropped are left out unless include_closed is true or you ask for that status. Look here before creating an idea, so as not to make a second one.")]
    public object ListIdeas(
        [Description("Only this theme.")] string? theme = null,
        [Description("Only this status.")] string? status = null,
        [Description("Include the ideas that are done or dropped.")] bool? include_closed = null)
    {
        var scope = _callers.Current.Scope;
        return McpTools.Reject(() =>
        {
            var (ideas, themes) = _ideas.Listing(scope, theme, IdeaStatusWords.Parse(status), include_closed == true);
            return (object)new { ideas = ideas.Select(IdeaSummaryResource.From).ToList(), themes };
        });
    }

    [McpServerTool(Name = "get_idea", Title = "Read an idea", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [McpAccess(Permissions.NotesRead)]
    [Description("Reads an idea: its card (title, pitch, theme, status, next step, links), its summary and body with its history, the version of the card, and the Markdown files of its folder (read one with read_note, source and path as given).")]
    public object GetIdea([Description("The slug of the idea, as list_ideas gives it.")] string slug)
    {
        var caller = _callers.Current;
        return McpTools.Reject(() =>
        {
            var idea = _ideas.Get(caller.Scope, slug, caller.Has(Permissions.NotesWrite));
            var source = _catalog.List(caller.Scope).First(s => s.Id == idea.SourceId).Name;
            return (object)new { source, idea = IdeaResource.From(idea) };
        });
    }

    [McpServerTool(Name = "create_idea", Title = "Create an idea", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpAccess(Permissions.NotesWrite, Writes = true)]
    [Description("Creates an idea in the incubator: a folder with its card. Only the title is required. Keep the pitch to one sentence and the summary short; a long explanation goes in a file of the folder (write_idea_file). Check list_ideas first.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Major Code Smell", "S107:Methods should not have too many parameters", Justification = "The arguments of a tool are its contract with the assistant: one named, optional field of the card each.")]
    public async Task<object> CreateIdea(
        [Description("The title.")] string title,
        CancellationToken cancellationToken,
        [Description("One sentence.")] string? pitch = null,
        [Description("A theme (free text; reuse one that list_ideas shows).")] string? theme = null,
        [Description("idea (the default), exploring, ready, in-progress, paused, done or dropped.")] string? status = null,
        [Description("The next step.")] string? next = null,
        [Description("A short summary.")] string? summary = null,
        [Description("Addresses (http or https) that belong to the idea.")] string[]? links = null)
    {
        var caller = _callers.Current;
        return await McpTools.RejectAsync(async () => (object)IdeaResource.From(await _ideas.CreateAsync(new NoteActor(caller.Scope, caller.Name), new NewIdea(title, pitch, theme, IdeaStatusWords.Parse(status), next, summary, links), cancellationToken)));
    }

    [McpServerTool(Name = "update_idea", Title = "Change an idea", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpAccess(Permissions.NotesWrite, Writes = true)]
    [Description("Changes the card of an idea: only what you give changes. A new status adds its dated line to the history. Keep the summary and the next step up to date when the idea moves. Closing an idea (done, dropped) is a status; it does not delete it.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Major Code Smell", "S107:Methods should not have too many parameters", Justification = "The arguments of a tool are its contract with the assistant: one named, optional field of the card each.")]
    public async Task<object> UpdateIdea(
        [Description("The slug of the idea.")] string slug,
        CancellationToken cancellationToken,
        [Description("The new title.")] string? title = null,
        [Description("The new pitch.")] string? pitch = null,
        [Description("The new theme.")] string? theme = null,
        [Description("The new status: idea, exploring, ready, in-progress, paused, done or dropped.")] string? status = null,
        [Description("The new next step.")] string? next = null,
        [Description("The new summary (replaces the text before the first heading of the card).")] string? summary = null,
        [Description("All the addresses of the idea (replaces the list).")] string[]? links = null)
    {
        var caller = _callers.Current;
        return await McpTools.RejectAsync(async () => (object)IdeaResource.From(await _ideas.UpdateAsync(new NoteActor(caller.Scope, caller.Name), slug, new IdeaChange(title, pitch, theme, IdeaStatusWords.Parse(status), next, summary, links), null, cancellationToken)));
    }

    [McpServerTool(Name = "write_idea_file", Title = "Write a file of an idea", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [McpAccess(Permissions.NotesWrite, Writes = true)]
    [Description("Writes a Markdown file in the folder of an idea (spec.md, questions.md, research.md): created, or replaced when it exists, so read it first to add to it. It is never idea.md: the card is changed with update_idea.")]
    public async Task<object> WriteIdeaFile(
        [Description("The slug of the idea.")] string slug,
        [Description("The name of the file, ending in .md, such as spec.md.")] string name,
        [Description("The whole text of the file.")] string content,
        CancellationToken cancellationToken)
    {
        var caller = _callers.Current;
        return await McpTools.RejectAsync(async () => (object)new { path = await _ideas.WriteFileAsync(new NoteActor(caller.Scope, caller.Name), slug, name, content, cancellationToken) });
    }

    [McpServerTool(Name = "delete_idea_file", Title = "Remove a file of an idea", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [McpAccess(Permissions.NotesWrite, Writes = true)]
    [Description("Removes a Markdown file from the folder of an idea (a Git vault keeps it in its history, a plain folder in its trash). The person confirms it first.")]
    public async Task<object> DeleteIdeaFile([Description("The slug of the idea.")] string slug, [Description("The name of the file.")] string name, CancellationToken cancellationToken)
    {
        var caller = _callers.Current;
        return await McpTools.RejectAsync(async () =>
        {
            await _ideas.DeleteFileAsync(new NoteActor(caller.Scope, caller.Name), slug, name, cancellationToken);
            return (object)new { removed = true };
        });
    }

    [McpServerTool(Name = "delete_idea", Title = "Remove an idea", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [McpAccess(Permissions.NotesWrite, Writes = true)]
    [Description("Removes an idea with all its files (a Git vault keeps them in its history, a plain folder in its trash). The person confirms it first. To take an idea out of the incubator without losing it, set its status to done or dropped.")]
    public async Task<object> DeleteIdea([Description("The slug of the idea.")] string slug, CancellationToken cancellationToken)
    {
        var caller = _callers.Current;
        return await McpTools.RejectAsync(async () =>
        {
            await _ideas.DeleteAsync(new NoteActor(caller.Scope, caller.Name), slug, cancellationToken);
            return (object)new { removed = true };
        });
    }
}
