using CrestApps.OrchardCore.Psa.Analytics.Insights;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Psa.Analytics.Recipes;

/// <summary>
/// Describes <see cref="PsaInsightSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class PsaInsightSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(PsaInsightSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "What the nightly detection of PSA insights looks for: ticket volume spikes and agreements at risk.",
            (nameof(PsaInsightSettings.Enabled), Flag("Whether the nightly detection runs. Defaults to true.")),
            (nameof(PsaInsightSettings.VolumeWindowDays), WholeNumber("The latest days whose tickets are compared, 1 to 31. Defaults to 7.")),
            (nameof(PsaInsightSettings.VolumeBaselineWindows), WholeNumber("How many earlier windows of the same length make the usual volume, 2 to 26. Defaults to 8.")),
            (nameof(PsaInsightSettings.VolumeMinimumTickets), WholeNumber("The fewest tickets in the latest days for a spike, at least 1. Defaults to 10.")),
            (nameof(PsaInsightSettings.VolumeStandardDeviations), DecimalNumber("How many standard deviations over the usual volume a spike is, 0 to 10. Defaults to 2.")),
            (nameof(PsaInsightSettings.VolumeMinimumIncreasePercent), DecimalNumber("The least increase over the usual volume for a spike, in percent, 0 to 1000. Defaults to 50.")),
            (nameof(PsaInsightSettings.EndingWithinDays), WholeNumber("The days before its last day an agreement with no renewal is at risk, 0 (never) to 365. Defaults to 60.")),
            (nameof(PsaInsightSettings.BurnMinimumUsedPercent), DecimalNumber("The least share of an entitlement used for a burn warning, in percent, 0 to 100. Defaults to 50.")),
            (nameof(PsaInsightSettings.BurnLeadPoints), DecimalNumber("How many points the share used must be ahead of the share of the period gone, 1 to 100. Defaults to 25.")),
            (nameof(PsaInsightSettings.MarginDays), WholeNumber("The latest days an agreement's margin is measured over, 7 to 366. Defaults to 90.")),
            (nameof(PsaInsightSettings.MinimumMarginPercent), DecimalNumber("The margin under which an agreement is at risk, in percent, -100 to 100. Defaults to 20.")),
            (nameof(PsaInsightSettings.SlaBreachDays), WholeNumber("The latest days whose tickets are checked for service level breaches, 1 to 366. Defaults to 30.")),
            (nameof(PsaInsightSettings.SlaBreachMinimum), WholeNumber("The fewest tickets with a breach for an agreement to be at risk, 0 (never) to 1000. Defaults to 3.")));
}
