using System.Text;

namespace Mnemarr.Core.Indexing;

/// <summary>A <c>[[wikilink]]</c> of a note: the name or path it points at (lower case, no extension, no heading, written from the root of the source), and its text if it has one.</summary>
public sealed record WikiLink(string Target, string? Alias);

/// <summary>A <c>[[link]]</c> or <c>![[embed]]</c> found in the text of a note: what is between the brackets, and whether it was an embed.</summary>
public sealed record WikiToken(string Inner, bool Embedded);

/// <summary>What a <c>[[...]]</c> or <c>![[...]]</c> is: an embedded image (the file it names), a link to a note (its normalised target and its text), or nothing the index keeps.</summary>
public abstract record WikiKind
{
    /// <summary>An embedded image, and the width in pixels Obsidian lets a note ask for (<c>![[picture.png|700]]</c>); null when it asks for none.</summary>
    public sealed record Image(string File, int? Width = null) : WikiKind;

    public sealed record Note(string Target, string Text, string? Heading = null) : WikiKind;

    public sealed record Nothing : WikiKind;
}

/// <summary>What a note says about itself and about other notes: the notes it links to, the files it embeds, and its tags.</summary>
public sealed record NoteMeta(IReadOnlyList<WikiLink> Links, IReadOnlyList<string> Embeds, IReadOnlyList<string> Tags, IReadOnlyList<string>? RelativeLinks = null)
{
    public static NoteMeta Empty { get; } = new([], [], []);

    /// <summary>The form a link target is stored in: lower case, without the extension of a note.</summary>
    private static string NoteTarget(string path)
    {
        var lower = path.ToLowerInvariant();
        var extension = MarkdownNotes.MarkdownExtensions.FirstOrDefault(known => lower.EndsWith(known, StringComparison.Ordinal));
        return extension is null ? lower : lower[..^extension.Length];
    }

    /// <summary>
    /// The links as paths from the root of the source. <c>[[../01 - Topic A/Index]]</c>, written in the note <c>04 - Topic B/Basics.md</c>, points at
    /// <c>01 - topic a/index</c>: Obsidian reads it from the folder of the note. A link that climbs out of the source points at nothing and is dropped.
    /// </summary>
    public NoteMeta ResolvedFrom(string notePath)
    {
        var resolved = new List<WikiLink>();
        foreach (var link in Links)
        {
            if (NotePaths.FromFolderTarget(notePath, link.Target) is { } target)
            {
                resolved.Add(link with { Target = target });
            }
        }

        // An ordinary Markdown link to a note (`[text](../Topic/Note.md)`) is a link like a wikilink, from the root of the source: it gives backlinks too.
        foreach (var target in (RelativeLinks ?? []).Select(address => NotePaths.RelativePath(notePath, address)).OfType<string>().Select(NoteTarget))
        {
            if (resolved.Count < MarkdownNotes.MaxLinks && !resolved.Any(link => link.Target == target))
            {
                resolved.Add(new WikiLink(target, null));
            }
        }

        return this with { Links = resolved, RelativeLinks = null };
    }
}

/// <summary>
/// Reads the links and the tags of a Markdown note the way Obsidian does: <c>[[note]]</c>, <c>[[note|text]]</c>, <c>[[note#heading]]</c>,
/// <c>![[image.png]]</c>, <c>#tag</c> and the <c>tags</c> of the front matter. Code (fenced or inline) says nothing. A note is untrusted text,
/// so it is read by hand in one pass, with a bound on what it can make the index hold.
/// </summary>
public static class MarkdownNotes
{
    /// <summary>
    /// The version of the reading of links and tags, stored with each note. A note read by another version has its links and tags read again at the
    /// next pass, without being cut again: raise it with a change to how a link or a tag is read (1: the first reading; 2: ordinary Markdown links to notes are links too).
    /// </summary>
    public const int Version = 2;

    private const int MaxItems = 200;
    internal const int MaxLinks = 200;
    internal const int MaxLength = 200;

    /// <summary>The most characters between <c>[[</c> and <c>]]</c>: a target, a bar and an alias, each bounded.</summary>
    private const int MaxInner = (2 * MaxLength) + 10;
    internal static readonly string[] MarkdownExtensions = [".md", ".markdown"];

    /// <summary>A note is a visible Markdown file inside a source, as everywhere (ADR 0023 §2): plain names, none hidden, with a Markdown extension. The path is relative and uses <c>/</c>.</summary>
    public static bool IsNote(string path) =>
        MarkdownExtensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) && path.Split('/').All(part => part.Length > 0 && !part.StartsWith('.'));

    public static NoteMeta Parse(string markdown)
    {
        var text = markdown.TrimStart('\uFEFF');
        var (length, frontTags) = FrontMatter.Split(text);
        var body = text[length..];
        var links = new List<WikiLink>();
        var embeds = new List<string>();
        var tags = new List<string>(frontTags);
        foreach (var (line, fenced) in Lines(body))
        {
            if (!fenced)
            {
                ReadLine(line, links, embeds, tags);
            }
        }

        var relative = new List<string>();
        Rewrite(body, _ => null, destination => CollectNoteAddress(destination, relative));
        return new NoteMeta(Distinct(links, link => link.Target + "|" + link.Alias), [.. embeds.Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxItems)], [.. tags.Distinct(StringComparer.Ordinal).Take(MaxItems)], [.. relative.Distinct(StringComparer.Ordinal).Take(MaxItems)]);
    }

    /// <summary>Notes the address of an ordinary link when it names a note (a relative address that ends in <c>.md</c> or <c>.markdown</c>); never rewrites it.</summary>
    private static string? CollectNoteAddress(string destination, List<string> found)
    {
        var end = destination.IndexOfAny(['#', '?', ' ']);
        var address = end >= 0 ? destination[..end] : destination;
        if (MarkdownExtensions.Any(extension => address.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) && address.Length <= (2 * MaxLength))
        {
            found.Add(address);
        }

        return null;
    }

    /// <summary>
    /// The lines of the body of a note, each with whether it is in a fenced code block (the lines of the fences included): what a fence holds is
    /// code, and says nothing. A fence is three or more backticks or tildes, indented by at most three spaces, and is closed by the same character
    /// at least as many times (CommonMark): a <c>~~~</c> inside a block of backticks is code.
    /// </summary>
    private static IEnumerable<(string Line, bool Fenced)> Lines(string body)
    {
        char marker = '\0';
        var length = 0;
        foreach (var raw in body.ReplaceLineEndings("\n").Split('\n'))
        {
            var (kind, run) = FenceOf(raw);
            if (marker == '\0' && kind != '\0')
            {
                (marker, length) = (kind, run);
                yield return (raw, true);
            }
            else if (marker != '\0' && kind == marker && run >= length && raw.TrimStart(' ').Length == run)
            {
                marker = '\0';
                yield return (raw, true);
            }
            else
            {
                yield return (raw, marker != '\0');
            }
        }
    }

    /// <summary>The character and the length of the fence a line opens or closes (<c>\0</c> and 0 when it is not one).</summary>
    private static (char Kind, int Length) FenceOf(string line)
    {
        var indent = 0;
        while (indent < line.Length && indent <= 3 && line[indent] == ' ')
        {
            indent++;
        }

        if (indent > 3 || indent >= line.Length || line[indent] is not ('`' or '~'))
        {
            return ('\0', 0);
        }

        var kind = line[indent];
        var run = 0;
        while (indent + run < line.Length && line[indent + run] == kind)
        {
            run++;
        }

        return run >= 3 ? (kind, run) : ('\0', 0);
    }

    /// <summary>The note without its front matter: what is rendered. A BOM is dropped as well.</summary>
    public static string Body(string markdown)
    {
        var text = markdown.TrimStart('\uFEFF');
        return text[FrontMatter.Split(text).Length..];
    }

    /// <summary>The target of a link as it is stored and compared: no heading, no extension, trimmed, lower case. Null when there is nothing to point at.</summary>
    public static string? NormalizeTarget(string target)
    {
        var hash = target.IndexOf('#', StringComparison.Ordinal);
        var name = (hash >= 0 ? target[..hash] : target).Trim().Replace('\\', '/').Trim('/');
        foreach (var extension in MarkdownExtensions.Where(extension => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
        {
            name = name[..^extension.Length];
        }

        return name.Length is 0 or > MaxLength ? null : name.ToLowerInvariant();
    }

    private static List<WikiLink> Distinct(List<WikiLink> links, Func<WikiLink, string> key) =>
        [.. links.DistinctBy(key, StringComparer.Ordinal).Take(MaxItems)];

    private static string WithoutInlineCode(string line)
    {
        if (!line.Contains('`', StringComparison.Ordinal))
        {
            return line;
        }

        var result = new StringBuilder(line.Length);
        var inCode = false;
        foreach (var c in line)
        {
            if (c == '`')
            {
                inCode = !inCode;
                result.Append(' ');
                continue;
            }

            result.Append(inCode ? ' ' : c);
        }

        return result.ToString();
    }

    /// <summary>One line of a note: the links, embeds and tags that are in it, code left out.</summary>
    private static void ReadLine(string raw, List<WikiLink> links, List<string> embeds, List<string> tags)
    {
        var line = WithoutInlineCode(raw);
        var tokens = FindTokens(line);
        foreach (var token in tokens)
        {
            AddLink(InnerOf(raw, token), token.Embedded, links, embeds);
        }

        ReadTags(line, tokens, tags);
    }

    /// <summary>Where a <c>[[link]]</c> or <c>![[embed]]</c> is in a line: the start (at the <c>!</c> of an embed) and the end, past the closing brackets.</summary>
    private readonly record struct Span(int Start, int End, bool Embedded);

    private static string InnerOf(string line, Span token) => line[(token.Start + (token.Embedded ? 3 : 2))..(token.End - 2)];

    /// <summary>
    /// The links and embeds of a line, left to right, in one pass. The next <c>]]</c> is remembered, and a link must close within what a link can
    /// hold: a line of brackets must not cost a search for each. A <c>[[</c> that never closes is text.
    /// </summary>
    private static List<Span> FindTokens(string line)
    {
        var tokens = new List<Span>();
        var index = 0;
        var nextClose = -2;
        while (index < line.Length - 1)
        {
            if (line[index] != '[' || line[index + 1] != '[')
            {
                index++;
                continue;
            }

            var from = index + 2;
            if (nextClose != -1 && nextClose < from)
            {
                nextClose = line.IndexOf("]]", from, StringComparison.Ordinal);
            }

            if (nextClose >= 0 && nextClose - from <= MaxInner)
            {
                var embedded = index > 0 && line[index - 1] == '!';
                tokens.Add(new Span(embedded ? index - 1 : index, nextClose + 2, embedded));
                index = nextClose + 2;
            }
            else
            {
                index += 2;
            }
        }

        return tokens;
    }

    private static void ReadTags(string line, List<Span> tokens, List<string> tags)
    {
        var next = 0;
        var index = 0;
        while (index < line.Length)
        {
            if (next < tokens.Count && index == tokens[next].Start)
            {
                index = tokens[next++].End;
            }
            else if (StartsTag(line, index))
            {
                index = ReadTag(line, index, tags);
            }
            else
            {
                index++;
            }
        }
    }

    /// <summary>
    /// Rewrites the links and embeds of a note, outside code, with what <paramref name="replace"/> says (null leaves one as it was written):
    /// the same reading as the index's, so that what is shown and what is stored cannot disagree. <paramref name="replaceDestination"/>, if given,
    /// does the same for the destination of an ordinary Markdown link or image (<c>[text](destination)</c>).
    /// </summary>
    public static string Rewrite(string body, Func<WikiToken, string?> replace, Func<string, string?>? replaceDestination = null)
    {
        var result = new StringBuilder(body.Length);
        var first = true;
        foreach (var (line, fenced) in Lines(body))
        {
            if (!first)
            {
                result.Append('\n');
            }

            first = false;
            if (fenced)
            {
                result.Append(line);
            }
            else
            {
                RewriteLine(line, replace, replaceDestination, result);
            }
        }

        return result.ToString();
    }

    private static void RewriteLine(string raw, Func<WikiToken, string?> replace, Func<string, string?>? replaceDestination, StringBuilder result)
    {
        var masked = WithoutInlineCode(raw);
        var tokens = FindTokens(masked);
        var edits = tokens.Select(token => (token.Start, token.End, Text: replace(new WikiToken(InnerOf(raw, token), token.Embedded)))).ToList();
        if (replaceDestination is not null)
        {
            edits.AddRange(FindDestinations(masked, tokens).Select(span => (span.Start, span.End, Text: replaceDestination(raw[span.Start..span.End]))));
            edits.Sort((x, y) => x.Start.CompareTo(y.Start));
        }

        var position = 0;
        foreach (var (start, end, text) in edits)
        {
            if (start < position)
            {
                // Inside what was just written (a link inside the destination of another): left as it is.
                continue;
            }

            result.Append(raw, position, start - position);
            result.Append(text ?? raw[start..end]);
            position = end;
        }

        result.Append(raw, position, raw.Length - position);
    }

    /// <summary>
    /// The destinations of the ordinary Markdown links and images of a line (<c>](destination)</c> or <c>](destination "title")</c>), outside the
    /// wikilinks: bounded in length, one pass, so that a line of <c>](</c> does not cost more than what a destination can hold for each.
    /// </summary>
    private static List<Span> FindDestinations(string line, List<Span> tokens)
    {
        var found = new List<Span>();
        var inside = 0;
        var position = 0;
        while (position < line.Length)
        {
            var open = line.IndexOf("](", position, StringComparison.Ordinal);
            if (open < 0)
            {
                break;
            }

            while (inside < tokens.Count && tokens[inside].End <= open)
            {
                inside++;
            }

            var from = open + 2;
            var end = DestinationEnd(line, from);
            var inWikilink = inside < tokens.Count && tokens[inside].Start <= open;
            if (end > from && !inWikilink)
            {
                found.Add(new Span(from, end, false));
                position = end;
            }
            else
            {
                position = from;
            }
        }

        return found;
    }

    /// <summary>Where the destination that starts at <paramref name="from"/> ends (at a <c>)</c> or a space), or -1 when it is empty, too long, or written between angle brackets.</summary>
    private static int DestinationEnd(string line, int from)
    {
        var end = from;
        while (end < line.Length && end - from <= MaxLength && line[end] is not (')' or ' ' or '\t'))
        {
            end++;
        }

        var closed = end < line.Length && line[end] is ')' or ' ' or '\t';
        return closed && end - from <= MaxLength && line[from] != '<' ? end : -1;
    }

    /// <summary>A <c>#</c> that opens a tag: at the start of the line, after a space or after <c>[</c> (so not <c>C#</c>, not the anchor of a link such as <c>(#setup)</c>).</summary>
    private static bool StartsTag(string line, int index) =>
        line[index] == '#' && (index == 0 || char.IsWhiteSpace(line[index - 1]) || line[index - 1] is '[');

    /// <summary>Reads the tag that starts at <paramref name="index"/> (if it is one: a number, or a heading's <c>#</c>, is not) and returns where the line goes on.</summary>
    private static int ReadTag(string line, int index, List<string> tags)
    {
        var end = index + 1;
        while (end < line.Length && IsTagChar(line[end]))
        {
            end++;
        }

        var tag = line[(index + 1)..end].ToLowerInvariant();
        if (tag.Length is > 0 and <= MaxLength && tag.Any(char.IsLetter) && tags.Count < MaxItems)
        {
            tags.Add(tag);
        }

        return end;
    }

    /// <summary>The width an embedded image asks for: the alias is a number of pixels (<c>700</c>), or two (<c>700x300</c>, the height is left to the picture); anything else asks for none.</summary>
    private static int? WidthOf(string? alias)
    {
        var width = alias is null ? alias : alias.Split('x', 2)[0];
        return int.TryParse(width, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var pixels) && pixels is > 0 and <= MaxImageWidth ? pixels : null;
    }

    /// <summary>The widest an image may ask to be: more is a typing mistake, and the page shrinks an image to its column anyway.</summary>
    private const int MaxImageWidth = 4000;

    /// <summary>The target and the text of what is between the brackets: <c>target|text</c>.</summary>
    public static (string Target, string? Alias) Split(string inner)
    {
        var bar = inner.IndexOf('|', StringComparison.Ordinal);
        return ((bar >= 0 ? inner[..bar] : inner).Trim(), bar >= 0 ? inner[(bar + 1)..].Trim() : null);
    }

    /// <summary>
    /// What a token is, the one rule that the index and what is shown both follow: an embedded file of an image format is an image; anything else
    /// (a link, or a note embedded in place) is a link to a note if it names one; else nothing.
    /// </summary>
    public static WikiKind Classify(WikiToken token)
    {
        var (target, alias) = Split(token.Inner);
        var file = FileOf(target);
        if (token.Embedded && ImageFormats.Is(file))
        {
            return file.Length is > 0 and <= MaxLength ? new WikiKind.Image(file, WidthOf(alias)) : new WikiKind.Nothing();
        }

        if (NormalizeTarget(target) is not { } normalized)
        {
            return new WikiKind.Nothing();
        }

        var text = string.IsNullOrEmpty(alias) ? target : alias;
        return new WikiKind.Note(normalized, text, HeadingOf(target));
    }

    private static void AddLink(string inner, bool embedded, List<WikiLink> links, List<string> embeds)
    {
        var (_, alias) = Split(inner);
        switch (Classify(new WikiToken(inner, embedded)))
        {
            case WikiKind.Image image when embeds.Count < MaxItems * 2:
                embeds.Add(image.File);
                break;
            case WikiKind.Note note when links.Count < MaxItems * 2:
                links.Add(new WikiLink(note.Target, string.IsNullOrEmpty(alias) ? null : alias[..Math.Min(alias.Length, MaxLength)]));
                break;
            default:
                break;
        }
    }

    /// <summary>The heading a link names (<c>[[note#Heading]]</c>), or null.</summary>
    internal static string? HeadingOf(string target)
    {
        var hash = target.IndexOf('#', StringComparison.Ordinal);
        var heading = hash >= 0 ? target[(hash + 1)..].Trim() : string.Empty;
        return heading.Length is > 0 and <= MaxLength ? heading : null;
    }

    /// <summary>The file a link or an embed names: no heading, trimmed, with <c>/</c>.</summary>
    internal static string FileOf(string target)
    {
        var hash = target.IndexOf('#', StringComparison.Ordinal);
        return (hash >= 0 ? target[..hash] : target).Trim().Replace('\\', '/');
    }

    internal static bool IsTagChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '-' or '/';
}
