using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Invoicing.Recipes;

/// <summary>
/// Describes <see cref="BillingReviewSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class BillingReviewSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(BillingReviewSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "How billable work is reviewed and posted to invoices.",
            (nameof(BillingReviewSettings.DefaultGroupingPolicy), Text("The grouping policy of customers that don't choose one, such as Combined (one invoice for all work), Subject (one per ticket or work order), or Agreement or Project when their modules are on. Defaults to Combined.")),
            (nameof(BillingReviewSettings.DefaultCutOffDays), WholeNumber("How many days before today the cut-off day of a posting starts at, 0 (today, the default) to 366.").Minimum(0).Maximum(366)));
}
