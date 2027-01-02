using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Names the outcomes for people.
/// </summary>
public static class ImportOutcomeText
{
    /// <summary>
    /// Names an outcome.
    /// </summary>
    /// <param name="outcome">The outcome.</param>
    /// <param name="S">The localizer.</param>
    /// <returns>The name.</returns>
    public static string Describe(ImportOutcome outcome, IStringLocalizer S)
    {
        ArgumentNullException.ThrowIfNull(S);

        return outcome switch
        {
            ImportOutcome.Created => S["Created"],
            ImportOutcome.Matched => S["Already here"],
            ImportOutcome.Updated => S["Updated"],
            ImportOutcome.Unchanged => S["Unchanged"],
            ImportOutcome.NotCarried => S["Not carried"],
            ImportOutcome.Conflict => S["Needs a decision"],
            ImportOutcome.Failed => S["Failed"],
            _ => outcome.ToString(),
        };
    }
}
