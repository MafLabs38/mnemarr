using Mnemarr.Core.Journal;

namespace Mnemarr.Core.Test.Journal;

public sealed class JournalOptionsValidatorFixture
{
    private static string? Failure(JournalOptions options) => new JournalOptionsValidator().Validate(null, options).FailureMessage;

    [Theory]
    [InlineData(90)]
    [InlineData(0)]
    public void should_accept_the_default_retention_and_zero_which_keeps_the_notes_for_ever(int days)
    {
        Failure(new JournalOptions { RetentionDays = days }).Should().BeNull();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(JournalOptions.MaxRetentionDays + 1)]
    public void should_refuse_a_retention_out_of_range(int days)
    {
        Failure(new JournalOptions { RetentionDays = days }).Should().Contain("MNEMARR__JOURNAL__RETENTIONDAYS");
    }
}
