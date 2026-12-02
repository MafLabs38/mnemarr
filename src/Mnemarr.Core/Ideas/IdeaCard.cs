using System.Globalization;
using System.Text;
using Mnemarr.Core.Declarative;
using YamlDotNet.Serialization;

namespace Mnemarr.Core.Ideas;

/// <summary>
/// The card of an idea, <c>idea.md</c> of its folder (ADR 0052): a front matter that says what the list shows, then a free body whose first paragraph, before the first heading, is the summary. Whatever else
/// the front matter holds (a person's own keys) is kept when the card is written again.
/// </summary>
public sealed record IdeaCard(
    string Title,
    string Pitch,
    string Theme,
    IdeaStatus Status,
    string Next,
    DateOnly Created,
    DateOnly Updated,
    IReadOnlyList<string> Links,
    string Body)
{
    /// <summary>The longest summary the list shows.</summary>
    public const int SummaryChars = 400;

    public const int MaxTitle = 200;
    public const int MaxPitch = 400;
    public const int MaxTheme = 80;
    public const int MaxNext = 400;
    public const int MaxLinks = 20;
    public const int MaxLink = 500;
    public const int MaxBody = 200_000;

    /// <summary>The keys of the front matter that are not the ones above, as the person wrote them.</summary>
    public IReadOnlyDictionary<string, object?> Other { get; init; } = new Dictionary<string, object?>();

    /// <summary>A status the person wrote that is not one of the list (<c>blocked</c>): kept as written until a status is chosen, so that changing something else does not rewrite it as <c>idea</c>. <see cref="Status"/> reads as <c>idea</c> meanwhile.</summary>
    public string? UnknownStatus { get; init; }

    private const string TitleKey = "title";
    private const string PitchKey = "pitch";
    private const string ThemeKey = "theme";
    private const string StatusKey = "status";
    private const string NextKey = "next";
    private const string LinksKey = "links";

    private static readonly HashSet<string> Known = new([TitleKey, PitchKey, ThemeKey, StatusKey, NextKey, "created", "updated", LinksKey], StringComparer.Ordinal);

    /// <summary>The text before the first heading of the body.</summary>
    public string Summary => SummaryOf(Body);

    public static string SummaryOf(string body)
    {
        var end = HeadingStart(body);
        var summary = end < 0 ? body : body[..end];
        return summary.Trim();
    }

    /// <summary>Where the first heading line starts, or -1.</summary>
    private static int HeadingStart(string body)
    {
        var position = 0;
        while (position < body.Length)
        {
            if (body[position] == '#')
            {
                return position;
            }

            var next = body.IndexOf('\n', position);
            if (next < 0)
            {
                return -1;
            }

            position = next + 1;
        }

        return -1;
    }

    /// <summary>The same body with a new summary: what comes from the first heading on is kept.</summary>
    public static string WithSummary(string body, string summary)
    {
        var end = HeadingStart(body);
        var rest = end < 0 ? string.Empty : body[end..];
        var text = summary.Trim();
        if (text.Length == 0)
        {
            return rest;
        }

        return rest.Length == 0 ? text + "\n" : text + "\n\n" + rest;
    }

    /// <summary>The same body with a dated line added at the end of its History section (the section is made when there is none).</summary>
    public static string WithHistory(string body, string line)
    {
        const string heading = "## History";
        var lines = body.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').ToList();
        var start = lines.FindIndex(l => l.TrimEnd().Equals(heading, StringComparison.OrdinalIgnoreCase));
        if (start < 0)
        {
            return body.TrimEnd() + (body.Trim().Length == 0 ? string.Empty : "\n\n") + heading + "\n" + line + "\n";
        }

        var end = lines.FindIndex(start + 1, l => l.StartsWith('#'));
        end = end < 0 ? lines.Count : end;
        var last = end;
        while (last > start + 1 && lines[last - 1].Trim().Length == 0)
        {
            last--;
        }

        lines.Insert(last, line);
        var result = string.Join('\n', lines);
        return result.EndsWith('\n') ? result : result + "\n";
    }

    /// <summary>Reads a card. It is lenient, since people edit these files by hand: a missing field is empty, an unknown status is an idea, a title missing is the slug.</summary>
    public static IdeaCard Parse(string text, string slug)
    {
        var (front, body) = Split(text);
        var values = front is null ? new Dictionary<string, object?>() : ReadFront(front);
        // A value that is not a scalar (a list or a map where text was expected) is not read as text and is kept with the other keys, as written.
        string Text(string key)
        {
            if (values.TryGetValue(key, out var value) && value is not (null or List<object> or Dictionary<object, object>))
            {
                values.Remove(key);
                return Clean(value.ToString());
            }

            return string.Empty;
        }

        var title = Text(TitleKey);
        var pitch = Text(PitchKey);
        var theme = Text(ThemeKey);
        var next = Text(NextKey);
        var statusText = Text(StatusKey);
        var status = IdeaStatuses.TryParse(statusText, out var parsed) ? parsed : IdeaStatus.Idea;
        var created = Date(Text("created"));
        var updated = Date(Text("updated"));
        var links = ReadLinks(values);
        return new IdeaCard(title.Length == 0 ? slug : title, pitch, theme, status, next, created ?? updated ?? default, updated ?? created ?? default, links, body.Trim('\r', '\n'))
        {
            Other = values,
            UnknownStatus = statusText.Length > 0 && !IdeaStatuses.TryParse(statusText, out _) ? statusText : null,
        };
    }

    /// <summary>One address as text, or a list of them: both are what a person might write.</summary>
    private static List<string> ReadLinks(Dictionary<string, object?> values)
    {
        if (!values.TryGetValue(LinksKey, out var raw))
        {
            return [];
        }

        if (raw is List<object> list)
        {
            values.Remove(LinksKey);
            return [.. list.Select(item => Clean(item?.ToString())).Where(l => l.Length > 0)];
        }

        if (raw is string single)
        {
            values.Remove(LinksKey);
            return Clean(single).Length > 0 ? [Clean(single)] : [];
        }

        return [];
    }

    /// <summary>The file: the front matter, then the body.</summary>
    public string Render()
    {
        var text = new StringBuilder("---\n");
        Line(text, TitleKey, Title);
        Line(text, PitchKey, Pitch);
        Line(text, ThemeKey, Theme);
        Line(text, StatusKey, UnknownStatus ?? IdeaStatuses.NameOf(Status));
        Line(text, NextKey, Next);
        text.Append("created: ").Append(Created.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append('\n');
        text.Append("updated: ").Append(Updated.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append('\n');
        if (Links.Count > 0)
        {
            text.Append("links: [ ").AppendJoin(", ", Links.Select(Quote)).Append(" ]\n");
        }

        // A key that the card writes itself is never written twice, whatever a hand-edited value of it was.
        var other = Other.Where(pair => pair.Key != LinksKey || Links.Count == 0).Where(pair => !Known.Contains(pair.Key) || !IsWritten(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value);
        if (other.Count > 0)
        {
            text.Append(Writer.Serialize(other));
        }

        text.Append("---\n");
        if (Body.Length > 0)
        {
            text.Append(Body.TrimEnd()).Append('\n');
        }

        return text.ToString();
    }

    private bool IsWritten(string key) => key switch
    {
        TitleKey or StatusKey or "created" or "updated" => true,
        PitchKey => Pitch.Length > 0,
        ThemeKey => Theme.Length > 0,
        NextKey => Next.Length > 0,
        LinksKey => Links.Count > 0,
        _ => false,
    };

    private static readonly ISerializer Writer = new SerializerBuilder().Build();

    private static void Line(StringBuilder text, string key, string value)
    {
        if (value.Length > 0 || key is TitleKey or StatusKey)
        {
            text.Append(key).Append(": ").Append(NeedsQuotes(value) ? Quote(value) : value).Append('\n');
        }
    }

    private static bool NeedsQuotes(string value) =>
        value.Length == 0
        || value != value.Trim()
        || "[]{}&*!|>'\"%@`#,?:-".Contains(value[0], StringComparison.Ordinal)
        || value.Contains(": ", StringComparison.Ordinal)
        || value.Contains(" #", StringComparison.Ordinal)
        || value.EndsWith(':')
        || value.ToLowerInvariant() is "true" or "false" or "null" or "yes" or "no" or "on" or "off" or "~"
        || double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _);

    private static string Quote(string value) => "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    /// <summary>One line, trimmed: a field of the card is never more than one line.</summary>
    internal static string Clean(string? value) => string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static DateOnly? Date(string text)
    {
        var day = text.Length >= 10 ? text[..10] : text;
        return DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    private static (string? Front, string Body) Split(string text)
    {
        var normal = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (!normal.StartsWith("---\n", StringComparison.Ordinal))
        {
            return (null, normal);
        }

        var end = normal.IndexOf("\n---", 4, StringComparison.Ordinal);
        if (end < 0)
        {
            return (null, normal);
        }

        var after = normal.IndexOf('\n', end + 1);
        var body = after < 0 ? string.Empty : normal[(after + 1)..];
        return (normal[4..end], body);
    }

    private static Dictionary<string, object?> ReadFront(string front)
    {
        try
        {
            ConfigurationYaml.CheckShape(front, "The front matter");
            return new DeserializerBuilder().Build().Deserialize<Dictionary<string, object?>?>(front) ?? [];
        }
        catch (Exception ex) when (ex is YamlDotNet.Core.YamlException or RejectedException or InvalidCastException)
        {
            // A front matter that is not YAML is a card with nothing but its body: the person sees it, and the next write repairs it.
            return [];
        }
    }
}
