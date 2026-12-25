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
            "What billing review starts with when it puts approved work on invoices.",
            (nameof(BillingReviewSettings.DefaultGroupingPolicy), Text("The grouping policy of customers that choose none, such as Agreement. Combined, the default, puts all of a customer's items in a currency on one invoice.")),
            (nameof(BillingReviewSettings.DefaultCutOffDays), WholeNumber("How many days before today the cut-off day of a posting starts at. 0, the default, is today.")));
}
