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
            "How expenses are reimbursed through payroll and checked for duplicates.",
            (nameof(ExpenseSettings.ReimbursementPayCodeId), Text("The id of the pay code reimbursements are paid under, or null to give payroll no pay inputs.")),
            (nameof(ExpenseSettings.DuplicateWindowDays), WholeNumber("How many days apart two expenses may be and still be looked at as duplicates, 0 (the same day, the default) to 31.").Minimum(0).Maximum(31)));
}
