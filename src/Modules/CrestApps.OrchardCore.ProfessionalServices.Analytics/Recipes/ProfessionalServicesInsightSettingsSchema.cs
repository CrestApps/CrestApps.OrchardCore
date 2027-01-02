using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Recipes;

/// <summary>
/// Describes <see cref="ProfessionalServicesInsightSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class ProfessionalServicesInsightSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ProfessionalServicesInsightSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "The thresholds of the professional services insight cards. A value out of its range is brought into it.",
            (nameof(ProfessionalServicesInsightSettings.Enabled), Flag("Whether the nightly detection runs. Defaults to true.")),
            (nameof(ProfessionalServicesInsightSettings.VolumeWindowDays), WholeNumber("The latest days whose tickets are compared, 1 to 31. Defaults to 7.")),
            (nameof(ProfessionalServicesInsightSettings.VolumeBaselineWindows), WholeNumber("How many earlier windows of the same length make the usual volume, 2 to 26. Defaults to 8.")),
            (nameof(ProfessionalServicesInsightSettings.VolumeMinimumTickets), WholeNumber("The fewest tickets in the latest days for a spike, at least 1. Defaults to 10.")),
            (nameof(ProfessionalServicesInsightSettings.VolumeStandardDeviations), DecimalNumber("How many standard deviations over the usual volume a spike is, 0 to 10. Defaults to 2.")),
            (nameof(ProfessionalServicesInsightSettings.VolumeMinimumIncreasePercent), DecimalNumber("The least increase over the usual volume for a spike, in percent, 0 to 1000. Defaults to 50.")),
            (nameof(ProfessionalServicesInsightSettings.EndingWithinDays), WholeNumber("How many days before its last day an agreement with no renewal is at risk, 0 (never) to 365. Defaults to 60.")),
            (nameof(ProfessionalServicesInsightSettings.BurnMinimumUsedPercent), DecimalNumber("The least share of an entitlement used for a burn warning, in percent, 0 to 100. Defaults to 50.")),
            (nameof(ProfessionalServicesInsightSettings.BurnLeadPoints), DecimalNumber("How many points the share used must be ahead of the share of the period gone, 1 to 100. Defaults to 25.")),
            (nameof(ProfessionalServicesInsightSettings.MarginDays), WholeNumber("The latest days the margin of an agreement is measured over, 7 to 366. Defaults to 90.")),
            (nameof(ProfessionalServicesInsightSettings.MinimumMarginPercent), DecimalNumber("The margin under which an agreement is at risk, in percent, -100 to 100. Defaults to 20.")),
            (nameof(ProfessionalServicesInsightSettings.SlaBreachDays), WholeNumber("The latest days whose tickets are checked for service level breaches, 1 to 366. Defaults to 30.")),
            (nameof(ProfessionalServicesInsightSettings.SlaBreachMinimum), WholeNumber("The fewest tickets with a breach for an agreement to be at risk, 0 (never) to 1000. Defaults to 3.")));
}
