using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.Workforce.ContactCenter.TimeTracking;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Workforce.ContactCenter.Recipes;

/// <summary>
/// Describes <see cref="ContactCenterTimeStages"/> for the Settings recipe step.
/// </summary>
internal sealed class ContactCenterTimeStagesSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ContactCenterTimeStages);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "The Time Tracker stage of each agent state and break reason. The stages are named by id.",
            (nameof(ContactCenterTimeStages.States), MapOf(RecipeStepSchemaBuilders.String(), "The stage of each agent state, by the state's name; a state with no stage isn't tracked.")),
            (nameof(ContactCenterTimeStages.Reasons), MapOf(RecipeStepSchemaBuilders.String(), "The stage of a state's reason, by the reason's name, such as Lunch for a break; it comes before the state's stage.")));
}
