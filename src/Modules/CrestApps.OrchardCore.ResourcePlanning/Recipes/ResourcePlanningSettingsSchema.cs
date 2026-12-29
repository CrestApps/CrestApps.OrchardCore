using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.ResourcePlanning.Recipes;

/// <summary>
/// Describes <see cref="ResourcePlanningSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class ResourcePlanningSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ResourcePlanningSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "What resource planning uses for people whose capacity profile doesn't say.",
            (nameof(ResourcePlanningSettings.DefaultMinutesPerDay), WholeNumber("The minutes of a work day of a person with neither a profile nor a Staff contract, 0 to 1440. Defaults to 480.").Minimum(0).Maximum(1440)),
            (nameof(ResourcePlanningSettings.DefaultWorkDays), ListOf(Choice<DayOfWeek>("A day of the week."), "The work days of a person whose profile names none. Defaults to Monday to Friday.")),
            (nameof(ResourcePlanningSettings.HolidayScheduleId), Text("The id of the Business Hours schedule whose closed dates are everybody's holidays, or null for none.")),
            (nameof(ResourcePlanningSettings.DefaultUtilizationTargetPercent), WholeNumber("The utilization target of a person whose profile names none, in percent, 0 to 200. Defaults to 80.").Minimum(0).Maximum(200)));
}
