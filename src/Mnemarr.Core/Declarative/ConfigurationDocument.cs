namespace Mnemarr.Core.Declarative;

/// <summary>
/// A configuration document (configuration as code, ADR 0020): the state that is wanted, in the shape of the rules behind it. A section that
/// is absent is not managed by the document and is left as it is; a section that is present is, even when it is empty.
/// </summary>
public sealed class ConfigurationDocument
{
    /// <summary>The memory vault: one object, because there is exactly one.</summary>
    public SourceEntry? Memory { get; set; }

    public List<SourceEntry>? Knowledge { get; set; }

    public List<SourceEntry>? ApplicationDocs { get; set; }

    /// <summary>The ideas vault (ADR 0052): a list for the shape's sake, with at most one entry.</summary>
    public List<SourceEntry>? Ideas { get; set; }

    /// <summary>The journal of the agents (ADR 0055): a list for the shape's sake, with at most one entry.</summary>
    public List<SourceEntry>? AgentsJournal { get; set; }
}

/// <summary>A source as the document says it. The name of the memory vault is optional (it is called <c>memory</c>); the mode is the default of its kind when it is not given.</summary>
public sealed class SourceEntry
{
    public string? Name { get; set; }

    public string? Path { get; set; }

    public string? Mode { get; set; }

    /// <summary>The Git repository the folder is the checkout of, if it is one (ADR 0022).</summary>
    public RepositoryEntry? Repository { get; set; }
}

/// <summary>A Git repository as the document says it: an https address, a branch (the default one when absent) and the name of a credential (none for a public repository).</summary>
public sealed class RepositoryEntry
{
    public string? Url { get; set; }

    public string? Branch { get; set; }

    public string? Credential { get; set; }
}
