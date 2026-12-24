using CrestApps.OrchardCore.Psa.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Psa.Recipes;

/// <summary>
/// Describes <see cref="PsaSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class PsaSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(PsaSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "The PSA settings, under Settings > PSA.",
            (nameof(PsaSettings.DefaultStageByDesk), MapOf(RecipeStepSchemaBuilders.String(), "The Time Tracker stage that time logged on a ticket starts in, by the id of the ticket's desk.")),
            (nameof(PsaSettings.TimeApprovalPeriod), Choice<TimeApprovalPeriod>("The period people's time is approved for when they have no pay schedule. SemiMonthly is the 1st to the 15th and the 16th to the end of the month. Defaults to Weekly.")));
}
