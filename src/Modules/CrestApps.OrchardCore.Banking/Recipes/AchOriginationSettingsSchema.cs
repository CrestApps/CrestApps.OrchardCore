using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Banking.Recipes;

/// <summary>
/// Describes <see cref="AchOriginationSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class AchOriginationSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(AchOriginationSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "The limits of the ACH network the site keeps to. The network changes them from time to time: check them with the bank.",
            (nameof(AchOriginationSettings.SameDayEntryLimit), DecimalNumber("The most one same-day entry may carry, in United States dollars.")),
            (nameof(AchOriginationSettings.NoticeWindowDays), WholeNumber("The banking days within which a notice of change is applied.")));
}
