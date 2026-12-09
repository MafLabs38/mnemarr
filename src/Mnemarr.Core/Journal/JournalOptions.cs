using Microsoft.Extensions.Options;

namespace Mnemarr.Core.Journal;

/// <summary>Settings of the journal of the agents, from the <c>Journal</c> section (see docs/configuration.md).</summary>
public sealed class JournalOptions
{
    public const int MaxRetentionDays = 3650;

    /// <summary>How long a note of the journal is kept after its last write, in days. 0 keeps them for ever.</summary>
    public int RetentionDays { get; set; } = 90;
}

public sealed class JournalOptionsValidator : IValidateOptions<JournalOptions>
{
    public ValidateOptionsResult Validate(string? name, JournalOptions options) =>
        options.RetentionDays is < 0 or > JournalOptions.MaxRetentionDays
            ? ValidateOptionsResult.Fail($"Journal:RetentionDays (MNEMARR__JOURNAL__RETENTIONDAYS) must be between 0 (keep for ever) and {JournalOptions.MaxRetentionDays}.")
            : ValidateOptionsResult.Success;
}
