using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Notes;
using Mnemarr.Core.Sources;

namespace Mnemarr.Core.Ideas;

/// <summary>An idea for the list: its card without the body, and the start of its summary.</summary>
public sealed record IdeaSummary(string Slug, string Title, string Pitch, string Theme, IdeaStatus Status, string Next, DateOnly Created, DateOnly Updated, string Summary, bool Closed);

/// <summary>An idea whole: its card, the version of the card (to send back with a change), the Markdown files of its folder (paths in the ideas vault, to open in the notes reader) and the vault they are in.</summary>
public sealed record IdeaDetail(Guid SourceId, string Slug, IdeaCard Card, string Version, IReadOnlyList<string> Files, bool CanWrite);

/// <summary>What a new idea says: only the title is required.</summary>
public sealed record NewIdea(string Title, string? Pitch = null, string? Theme = null, IdeaStatus? Status = null, string? Next = null, string? Summary = null, IReadOnlyList<string>? Links = null);

/// <summary>What a change to a card says: what is null stays as it is. A new status adds its dated line to the history.</summary>
public sealed record IdeaChange(string? Title = null, string? Pitch = null, string? Theme = null, IdeaStatus? Status = null, string? Next = null, string? Summary = null, IReadOnlyList<string>? Links = null);

/// <summary>
/// The incubator (ADR 0052): the ideas vault is one source of kind <see cref="SourceKind.Ideas"/>, an idea is a folder of it, and its card <c>idea.md</c> says what the list shows. Reading looks at the files
/// (a handful of small cards); every write goes through the note writer, so that it is atomic, indexed at once, audited and, in a Git vault, committed (ADR 0015, ADR 0023). A folder that holds no card is not an idea.
/// </summary>
public sealed partial class IdeaService
{
    public const string CardName = "idea.md";
    public const int MaxIdeas = 2000;
    public const int MaxSlug = 64;
    private const long MaxCardBytes = 1024 * 1024;

    private readonly SourceCatalog _catalog;
    private readonly SourcePaths _paths;
    private readonly NoteWriter _writer;
    private readonly TimeProvider _clock;

    public IdeaService(SourceCatalog catalog, SourcePaths paths, NoteWriter writer, TimeProvider clock)
    {
        _catalog = catalog;
        _paths = paths;
        _writer = writer;
        _clock = clock;
    }

    /// <summary>The ideas the caller may see, the latest change first. The closed ones (done, dropped) only when asked for.</summary>
    public IReadOnlyList<IdeaSummary> List(SourceScope scope, string? theme = null, IdeaStatus? status = null, bool includeClosed = false) =>
        Listing(scope, theme, status, includeClosed).Ideas;

    /// <summary>The themes that ideas already use, for the page to offer them.</summary>
    public IReadOnlyList<string> Themes(SourceScope scope) => Listing(scope, includeClosed: true).Themes;

    /// <summary>The ideas, and the themes of all ideas (closed ones too), from one reading of the vault.</summary>
    public (IReadOnlyList<IdeaSummary> Ideas, IReadOnlyList<string> Themes) Listing(SourceScope scope, string? theme = null, IdeaStatus? status = null, bool includeClosed = false)
    {
        var all = ReadAll(scope);
        var ideas = all.Where(idea => Wanted(idea, theme, status, includeClosed)).OrderByDescending(i => i.Updated).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase).ToList();
        var themes = all.Select(i => i.Theme).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        return (ideas, themes);
    }

    private static bool Wanted(IdeaSummary idea, string? theme, IdeaStatus? status, bool includeClosed)
    {
        if (status is { } wanted)
        {
            return idea.Status == wanted && (theme is null || string.Equals(idea.Theme, theme, StringComparison.OrdinalIgnoreCase));
        }

        return (includeClosed || !idea.Closed) && (theme is null || string.Equals(idea.Theme, theme, StringComparison.OrdinalIgnoreCase));
    }

    private List<IdeaSummary> ReadAll(SourceScope scope)
    {
        var (_, folder) = Vault(scope);
        var ideas = new List<IdeaSummary>();
        foreach (var directory in Directory.EnumerateDirectories(folder).Where(d => !Path.GetFileName(d).StartsWith('.')).Take(MaxIdeas))
        {
            var slug = Path.GetFileName(directory);
            if (!SlugRule().IsMatch(slug) || ReadCard(folder, directory, slug) is not var (card, _))
            {
                continue;
            }

            var summary = card.Summary;
            ideas.Add(new IdeaSummary(slug, card.Title, card.Pitch, card.Theme, card.Status, card.Next, card.Created, card.Updated, summary.Length > IdeaCard.SummaryChars ? summary[..IdeaCard.SummaryChars] : summary, IdeaStatuses.IsClosed(card.Status)));
        }

        return ideas;
    }

    public IdeaDetail Get(SourceScope scope, string slug, bool mayWrite)
    {
        var (source, folder) = Vault(scope);
        var directory = IdeaFolder(folder, slug);
        if (ReadCard(folder, directory, slug) is not var (card, version))
        {
            throw NoSuchIdea();
        }

        var files = Directory.EnumerateFiles(directory, "*.md").Select(Path.GetFileName).OfType<string>().Where(n => !n.Equals(CardName, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase)
            .Select(n => $"{slug}/{n}").Prepend($"{slug}/{CardName}").ToList();
        return new IdeaDetail(source.Id, slug, card, version, files, mayWrite && NoteRights.Evaluate(source.Kind, source.Mode, mayWriteNotes: true).CanWrite);
    }

    public async Task<IdeaDetail> CreateAsync(NoteActor actor, NewIdea request, CancellationToken cancellationToken)
    {
        var (source, folder) = Vault(actor.Scope);
        var title = Required(request.Title, "title", IdeaCard.MaxTitle);
        var today = Today();
        var status = request.Status ?? IdeaStatus.Idea;
        var body = IdeaCard.WithSummary(string.Empty, Body(request.Summary));
        body = IdeaCard.WithHistory(body, $"- {Day(today)}: created ({IdeaStatuses.NameOf(status)})");
        var card = new IdeaCard(title, Optional(request.Pitch, "pitch", IdeaCard.MaxPitch), Optional(request.Theme, "theme", IdeaCard.MaxTheme), status, Optional(request.Next, "next", IdeaCard.MaxNext), today, today, Links(request.Links), body);
        var slug = FreeSlug(folder, SlugOf(title));
        await _writer.CreateAsync(actor, source.Id, $"{slug}/{CardName}", card.Render(), cancellationToken);
        return Get(actor.Scope, slug, mayWrite: true);
    }

    /// <summary>Changes the fields of a card. <paramref name="expectedVersion"/> is the one that was read; without it (an assistant jotting something down) the card as it is now is changed.</summary>
    public async Task<IdeaDetail> UpdateAsync(NoteActor actor, string slug, IdeaChange change, string? expectedVersion, CancellationToken cancellationToken)
    {
        var (source, folder) = Vault(actor.Scope);
        if (ReadCard(folder, IdeaFolder(folder, slug), slug) is not var (card, version))
        {
            throw NoSuchIdea();
        }

        var today = Today();
        var body = change.Summary is null ? card.Body : IdeaCard.WithSummary(card.Body, Body(change.Summary));
        var status = change.Status ?? card.Status;
        if (change.Status is { } chosen && (card.UnknownStatus is not null || chosen != card.Status))
        {
            body = IdeaCard.WithHistory(body, $"- {Day(today)}: {card.UnknownStatus ?? IdeaStatuses.NameOf(card.Status)} → {IdeaStatuses.NameOf(chosen)}");
        }

        var next = new IdeaCard(
            change.Title is null ? card.Title : Required(change.Title, "title", IdeaCard.MaxTitle),
            change.Pitch is null ? card.Pitch : Optional(change.Pitch, "pitch", IdeaCard.MaxPitch),
            change.Theme is null ? card.Theme : Optional(change.Theme, "theme", IdeaCard.MaxTheme),
            status,
            change.Next is null ? card.Next : Optional(change.Next, "next", IdeaCard.MaxNext),
            card.Created == default ? today : card.Created,
            today,
            change.Links is null ? card.Links : Links(change.Links),
            body)
        {
            Other = card.Other,
            UnknownStatus = change.Status is null ? card.UnknownStatus : null,
        };
        await _writer.UpdateAsync(actor, source.Id, $"{slug}/{CardName}", next.Render(), expectedVersion ?? version, cancellationToken);
        return Get(actor.Scope, slug, mayWrite: true);
    }

    /// <summary>Writes a Markdown file of the idea's folder (a draft specification, questions, research): created, or replaced when it is there.</summary>
    public async Task<string> WriteFileAsync(NoteActor actor, string slug, string name, string content, CancellationToken cancellationToken)
    {
        var (source, folder) = Vault(actor.Scope);
        var directory = IdeaFolder(folder, slug);
        var file = FileName(name);
        if (ReadCard(folder, directory, slug) is null)
        {
            throw NoSuchIdea();
        }

        var path = $"{slug}/{file}";
        var full = Path.Combine(directory, file);
        if (File.Exists(full))
        {
            var version = NoteWriter.VersionOf(await File.ReadAllBytesAsync(full, cancellationToken));
            await _writer.UpdateAsync(actor, source.Id, path, content, version, cancellationToken);
        }
        else
        {
            await _writer.CreateAsync(actor, source.Id, path, content, cancellationToken);
        }

        return path;
    }

    public async Task DeleteFileAsync(NoteActor actor, string slug, string name, CancellationToken cancellationToken)
    {
        var (source, folder) = Vault(actor.Scope);
        IdeaFolder(folder, slug);
        await _writer.DeleteAsync(actor, source.Id, $"{slug}/{FileName(name)}", null, cancellationToken);
    }

    /// <summary>Removes an idea with all its Markdown files (a Git vault keeps them in its history, a plain folder in its trash). Closing an idea (done, dropped) is a status, not this.</summary>
    public async Task DeleteAsync(NoteActor actor, string slug, CancellationToken cancellationToken)
    {
        var (source, folder) = Vault(actor.Scope);
        var directory = IdeaFolder(folder, slug);
        if (ReadCard(folder, directory, slug) is null)
        {
            throw NoSuchIdea();
        }

        var names = Directory.EnumerateFiles(directory, "*.md").Select(Path.GetFileName).OfType<string>().OrderBy(n => n.Equals(CardName, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var name in names)
        {
            await _writer.DeleteAsync(actor, source.Id, $"{slug}/{name}", null, cancellationToken);
        }
    }

    private static RejectedException NoSuchIdea() => new(Problem.NotFound, "There is no such idea.");

    private (Source Source, string Folder) Vault(SourceScope scope)
    {
        var source = _catalog.List(scope).FirstOrDefault(s => s.Kind == SourceKind.Ideas) ?? throw new RejectedException(Problem.NotFound, "There is no ideas vault: declare a source of kind Ideas first.");
        try
        {
            return (source, _paths.AllowedFor(source));
        }
        catch (RejectedException)
        {
            throw new RejectedException(Problem.Conflict, "The folder of the ideas vault is not available.");
        }
    }

    private static string IdeaFolder(string vault, string slug) =>
        slug.Length <= MaxSlug && SlugRule().IsMatch(slug) ? Path.Combine(vault, slug) : throw NoSuchIdea();

    /// <summary>The card of an idea, or null: a card that is a link, or in a folder that is one, is not read (D-42: a source never goes through a link, and the vault of a Git source can hold one).</summary>
    private static (IdeaCard Card, string Version)? ReadCard(string vault, string directory, string slug)
    {
        var file = Path.Combine(directory, CardName);
        var info = new FileInfo(file);
        if (!info.Exists || info.Length > MaxCardBytes || SourcePaths.CrossesLink(file, vault))
        {
            return null;
        }

        var bytes = File.ReadAllBytes(file);
        return (IdeaCard.Parse(Encoding.UTF8.GetString(bytes), slug), NoteWriter.VersionOf(bytes));
    }

    private static string FileName(string name)
    {
        var trimmed = name.Trim();
        return FileRule().IsMatch(trimmed) && !trimmed.Equals(CardName, StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : throw new RejectedException(Problem.Invalid, "A file of an idea is a Markdown file at the root of its folder (letters, digits, spaces, dots, hyphens, ending in .md), and never idea.md: the card is changed with the idea.");
    }

    /// <summary>The slug of a title: lower case, letters and digits, hyphens between, at most 64 characters. Accents are folded by a table, not by Unicode normalisation, which the image does not have (it runs without ICU).</summary>
    public static string SlugOf(string title)
    {
        var plain = new StringBuilder();
        foreach (var c in title.ToLowerInvariant())
        {
            plain.Append(Fold(c));
        }

        var slug = Regex.Replace(plain.ToString(), "-{2,}", "-", RegexOptions.None, TimeSpan.FromSeconds(1)).Trim('-');
        slug = slug.Length > MaxSlug ? slug[..MaxSlug].Trim('-') : slug;
        return slug.Length == 0 ? "idea" : slug;
    }

    private const string Latin = "àáâãäåāăąa|çćčc|èéêëēėęěe|ìíîïīi|ñńn|òóôõöøōo|ùúûüūůu|ýÿy|šśs|žźżz|łl|đðd";

    private static readonly Dictionary<char, string> Folds = BuildFolds();

    private static Dictionary<char, string> BuildFolds()
    {
        var folds = new Dictionary<char, string> { ['ß'] = "ss", ['æ'] = "ae", ['œ'] = "oe" };
        foreach (var group in Latin.Split('|'))
        {
            foreach (var letter in group[..^1])
            {
                folds[letter] = group[^1].ToString();
            }
        }

        return folds;
    }

    private static string Fold(char c)
    {
        if (char.IsAsciiLetterOrDigit(c))
        {
            return c.ToString();
        }

        return Folds.TryGetValue(c, out var folded) ? folded : "-";
    }

    private static string FreeSlug(string folder, string slug)
    {
        if (!Directory.Exists(Path.Combine(folder, slug)))
        {
            return slug;
        }

        var n = 2;
        while (true)
        {
            var suffix = "-" + n.ToString(CultureInfo.InvariantCulture);
            var candidate = (slug.Length + suffix.Length > MaxSlug ? slug[..(MaxSlug - suffix.Length)].Trim('-') : slug) + suffix;
            if (!Directory.Exists(Path.Combine(folder, candidate)))
            {
                return candidate;
            }

            n++;
        }
    }

    private static string Required(string? value, string field, int max)
    {
        var text = Optional(value, field, max);
        return text.Length > 0 ? text : throw new RejectedException(Problem.Invalid, $"The {field} of an idea is required.");
    }

    private static string Optional(string? value, string field, int max)
    {
        var text = IdeaCard.Clean(value);
        return text.Length <= max ? text : throw new RejectedException(Problem.Invalid, $"The {field} of an idea is at most {max} characters.");
    }

    private static string Body(string? summary)
    {
        var text = (summary ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        if (text.Length > IdeaCard.MaxBody)
        {
            throw new RejectedException(Problem.Invalid, $"The summary of an idea is at most {IdeaCard.MaxBody} characters: a long text goes in a file of its folder.");
        }

        // The summary is what comes before the first heading: a heading in it would cut it short.
        return string.Join('\n', text.Split('\n').Select(line => line.StartsWith('#') ? " " + line : line));
    }

    private static List<string> Links(IReadOnlyList<string>? links)
    {
        var list = (links ?? []).Select(IdeaCard.Clean).Where(l => l.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        return list.Count <= IdeaCard.MaxLinks && list.All(l => l.Length <= IdeaCard.MaxLink && Uri.TryCreate(l, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            ? list
            : throw new RejectedException(Problem.Invalid, $"The links of an idea are at most {IdeaCard.MaxLinks} http or https addresses of at most {IdeaCard.MaxLink} characters.");
    }

    private DateOnly Today() => DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.None, 1000)]
    private static partial Regex SlugRule();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._ -]{0,100}\.md$", RegexOptions.None, 1000)]
    private static partial Regex FileRule();
}
