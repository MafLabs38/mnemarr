using Mnemarr.Core.Ideas;

namespace Mnemarr.Api.V1.Ideas;

/// <summary>An idea in the list: what the Incubator page draws on a line, and the start of its summary for the tooltip.</summary>
public sealed record IdeaSummaryResource(string Slug, string Title, string Pitch, string Theme, string Status, string Next, DateOnly Created, DateOnly Updated, string Summary, bool Closed)
{
    public static IdeaSummaryResource From(IdeaSummary idea) =>
        new(idea.Slug, idea.Title, idea.Pitch, idea.Theme, IdeaStatuses.NameOf(idea.Status), idea.Next, idea.Created, idea.Updated, idea.Summary, idea.Closed);
}

/// <summary>The ideas, the themes already used (for the page to offer them), the statuses in the order of their life, and whether the caller may write ideas. <c>vault</c> is false when no ideas vault is declared.</summary>
public sealed record IdeaListResource(bool Vault, IReadOnlyList<IdeaSummaryResource> Ideas, IReadOnlyList<string> Themes, IReadOnlyList<string> Statuses, bool CanWrite);

/// <summary>An idea whole. <c>files</c> are paths in the ideas vault (<c>sourceId</c>), opened in the notes reader; <c>version</c> is the card's, to send back with a change.</summary>
public sealed record IdeaResource(
    Guid SourceId, string Slug, string Title, string Pitch, string Theme, string Status, string Next, DateOnly Created, DateOnly Updated, IReadOnlyList<string> Links, string Summary, string Body, string Version, IReadOnlyList<string> Files, bool CanWrite)
{
    public static IdeaResource From(IdeaDetail idea) =>
        new(idea.SourceId, idea.Slug, idea.Card.Title, idea.Card.Pitch, idea.Card.Theme, IdeaStatuses.NameOf(idea.Card.Status), idea.Card.Next, idea.Card.Created, idea.Card.Updated, idea.Card.Links, idea.Card.Summary, idea.Card.Body, idea.Version, idea.Files, idea.CanWrite);
}

/// <summary>A new idea: only the title is required.</summary>
public sealed record CreateIdeaRequest(string Title, string? Pitch = null, string? Theme = null, string? Status = null, string? Next = null, string? Summary = null, IReadOnlyList<string>? Links = null);

/// <summary>A change to a card: what is left out stays. <c>version</c> is the one that was read: a card changed since is refused (409).</summary>
public sealed record UpdateIdeaRequest(string Version, string? Title = null, string? Pitch = null, string? Theme = null, string? Status = null, string? Next = null, string? Summary = null, IReadOnlyList<string>? Links = null);

public sealed record IdeaFileRequest(string Content);

public sealed record IdeaFileResource(string Path);

/// <summary>The words of the API and of the tools for a status, checked in one place.</summary>
internal static class IdeaStatusWords
{
    internal static IdeaStatus? Parse(string? status)
    {
        if (status is null)
        {
            return null;
        }

        return IdeaStatuses.TryParse(status, out var parsed)
            ? parsed
            : throw new Mnemarr.Core.RejectedException(Mnemarr.Core.Problem.Invalid, $"The status of an idea is one of: {string.Join(", ", IdeaStatuses.All.Select(IdeaStatuses.NameOf))}.");
    }
}
