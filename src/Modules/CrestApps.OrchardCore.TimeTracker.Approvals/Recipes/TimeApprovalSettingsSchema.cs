using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.TimeTracker.Approvals.Payroll;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Recipes;

/// <summary>
/// Describes <see cref="TimeApprovalSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class TimeApprovalSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(TimeApprovalSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "How approved time is given to payroll.",
            (nameof(TimeApprovalSettings.PayCodeId), Text("The id of the pay code approved time is paid under, or null to give payroll no pay inputs.")));
}
