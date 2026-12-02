namespace Mnemarr.Core.Ideas;

/// <summary>Where an idea is in its life (ADR 0052). A closed list: the page, the API and the tools all say the same words.</summary>
public enum IdeaStatus
{
    Idea,
    Exploring,
    Ready,
    InProgress,
    Paused,
    Done,
    Dropped,
}

/// <summary>The names of the statuses as they are written in a card and in the API (lower case, hyphenated), and what leaves the incubator.</summary>
public static class IdeaStatuses
{
    public static IReadOnlyList<IdeaStatus> All { get; } = Enum.GetValues<IdeaStatus>();

    public static string NameOf(IdeaStatus status) => status switch
    {
        IdeaStatus.InProgress => "in-progress",
        _ => status.ToString().ToLowerInvariant(),
    };

    public static bool TryParse(string? text, out IdeaStatus status)
    {
        var wanted = text?.Trim();
        var found = All.Where(candidate => string.Equals(NameOf(candidate), wanted, StringComparison.OrdinalIgnoreCase)).Cast<IdeaStatus?>().FirstOrDefault();
        status = found ?? IdeaStatus.Idea;
        return found is not null;
    }

    /// <summary>An idea that was built or let go leaves the incubator: it is not deleted, and stays searchable.</summary>
    public static bool IsClosed(IdeaStatus status) => status is IdeaStatus.Done or IdeaStatus.Dropped;
}
