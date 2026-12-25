using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Expenses.Portability;

/// <summary>
/// Describes <see cref="ExpenseSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class ExpenseSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ExpenseSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "How expenses are reimbursed and checked for duplicates.",
            (nameof(ExpenseSettings.ReimbursementPayCodeId), Text("The pay code reimbursements are paid under, or null to give payroll no pay inputs.")),
            (nameof(ExpenseSettings.DuplicateWindowDays), WholeNumber("How many days of difference still count as the same day when looking for duplicate expenses. 0 is the same day only.")));
}
