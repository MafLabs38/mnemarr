using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Mnemarr.Api.V1.Notes;
using Mnemarr.Api.V1.Security;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Ideas;
using Mnemarr.Core.Notes;

namespace Mnemarr.Api.V1.Ideas;

/// <summary>
/// The incubator (ADR 0052): the ideas of the ideas vault, one folder each with its card. Reading needs <c>notes.read</c>, writing <c>notes.write</c>, and the vault must be open for writing: the same rules as the notes,
/// through the same writer. Closing an idea (done, dropped) is a change of status; removing one takes its folder away.
/// </summary>
[ApiController]
[Route("api/v1/ideas")]
[Authorize(Policy = Permissions.NotesRead)]
[RequestSizeLimit(NotesController.MaxRequestBytes)]
public sealed class IdeasController : ControllerBase
{
    private readonly IdeaService _ideas;
    private readonly Mnemarr.Core.Sources.SourceCatalog _catalog;

    public IdeasController(IdeaService ideas, Mnemarr.Core.Sources.SourceCatalog catalog)
    {
        _ideas = ideas;
        _catalog = catalog;
    }

    private bool MayWrite => User.HasClaim(MnemarrClaims.Permission, Permissions.NotesWrite);

    private NoteActor Actor => new(User.Scope(), User.ActorName());

    /// <summary>The ideas the caller may see, the latest change first; the closed ones only with <c>includeClosed</c> (or when a status is asked for), of one theme or status when asked.</summary>
    [HttpGet]
    public IdeaListResource List([FromQuery] string? theme = null, [FromQuery] string? status = null, [FromQuery] bool includeClosed = false)
    {
        var scope = User.Scope();
        var vault = _catalog.List(scope).FirstOrDefault(source => source.Kind == Mnemarr.Core.Sources.SourceKind.Ideas);
        var statuses = IdeaStatuses.All.Select(IdeaStatuses.NameOf).ToList();
        if (vault is null)
        {
            return new IdeaListResource(false, [], [], statuses, false);
        }

        var ideas = _ideas.List(scope, theme, IdeaStatusWords.Parse(status), includeClosed);
        var canWrite = MayWrite && Mnemarr.Core.Notes.NoteRights.Evaluate(vault.Kind, vault.Mode, mayWriteNotes: true).CanWrite;
        return new IdeaListResource(true, [.. ideas.Select(IdeaSummaryResource.From)], _ideas.Themes(scope), statuses, canWrite);
    }

    [HttpGet("{slug}")]
    [ProducesResponseType<IdeaResource>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IdeaResource Get(string slug) => IdeaResource.From(_ideas.Get(User.Scope(), slug, MayWrite));

    [HttpPost]
    [Authorize(Policy = Permissions.NotesWrite)]
    [ProducesResponseType<IdeaResource>(StatusCodes.Status201Created)]
    public async Task<ActionResult<IdeaResource>> Create(CreateIdeaRequest request, CancellationToken cancellationToken)
    {
        var idea = await _ideas.CreateAsync(Actor, new NewIdea(request.Title, request.Pitch, request.Theme, IdeaStatusWords.Parse(request.Status), request.Next, request.Summary, request.Links), cancellationToken);
        return CreatedAtAction(nameof(Get), new { slug = idea.Slug }, IdeaResource.From(idea));
    }

    /// <summary>Changes the fields of a card with the version that was read; a change of status adds its dated line to the history.</summary>
    [HttpPatch("{slug}")]
    [Authorize(Policy = Permissions.NotesWrite)]
    public async Task<IdeaResource> Update(string slug, UpdateIdeaRequest request, CancellationToken cancellationToken) =>
        IdeaResource.From(await _ideas.UpdateAsync(Actor, slug, new IdeaChange(request.Title, request.Pitch, request.Theme, IdeaStatusWords.Parse(request.Status), request.Next, request.Summary, request.Links), request.Version, cancellationToken));

    /// <summary>Removes an idea with its Markdown files (a Git vault keeps them in its history, a plain folder in its trash).</summary>
    [HttpDelete("{slug}")]
    [Authorize(Policy = Permissions.NotesWrite)]
    public async Task<IActionResult> Delete(string slug, CancellationToken cancellationToken)
    {
        await _ideas.DeleteAsync(Actor, slug, cancellationToken);
        return NoContent();
    }

    /// <summary>Writes a Markdown file at the root of the idea's folder (a draft specification, questions): created, or replaced. Never <c>idea.md</c>: the card is changed with the idea.</summary>
    [HttpPut("{slug}/files/{name}")]
    [Authorize(Policy = Permissions.NotesWrite)]
    public async Task<IdeaFileResource> WriteFile(string slug, string name, IdeaFileRequest request, CancellationToken cancellationToken) =>
        new(await _ideas.WriteFileAsync(Actor, slug, name, request.Content, cancellationToken));

    [HttpDelete("{slug}/files/{name}")]
    [Authorize(Policy = Permissions.NotesWrite)]
    public async Task<IActionResult> DeleteFile(string slug, string name, CancellationToken cancellationToken)
    {
        await _ideas.DeleteFileAsync(Actor, slug, name, cancellationToken);
        return NoContent();
    }
}
