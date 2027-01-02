using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses.Drivers;

/// <summary>
/// Shows an expense category in its list (List and Grid layouts), and its editor.
/// </summary>
public sealed class ExpenseCategoryDisplayDriver : DisplayDriver<ExpenseCategory>
{
    private static readonly LocalizationSource _categorySource = LocalizationSource.Create<ExpenseCategoryDisplayDriver>("Category");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpenseCategoryDisplayDriver"/> class.
    /// </summary>
    public ExpenseCategoryDisplayDriver(IStringLocalizer<ExpenseCategoryDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(ExpenseCategory category, BuildDisplayContext context)
    {
        if (!ExpenseRows.IsRow(context))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        ExpenseRows.Mark(context, category.Name);

        return CombineAsync(
            View("ExpenseCategory_Fields_SummaryAdmin", category)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ExpenseCategory_Tags_SummaryAdmin", category)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("ExpenseCatalog_Buttons_SummaryAdmin", category.ItemId).Location("Actions:5"),
            View("ExpenseCatalog_ActionsMenu_SummaryAdmin", category.ItemId).Location("ActionsMenu:10"));
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(ExpenseCategory category, BuildEditorContext context)
        => Initialize<ExpenseCategoryViewModel>("ExpenseCategoryFields_Edit", model =>
        {
            model.Name = category.Name;
            model.Description = category.Description;
            model.Kind = category.Kind;
            model.GlCode = category.GlCode;
            model.TaxCategoryCode = category.TaxCategoryCode;
            model.BillableByDefault = category.BillableByDefault;
            model.ReceiptRequiredAbove = category.ReceiptRequiredAbove;
            model.DailyAllowance = category.DailyAllowance;
            model.MarkupPercent = category.MarkupPercent;
            model.Enabled = category.Enabled;
            model.Kinds =
            [
                new(S["Standard: an amount"], nameof(ExpenseCategoryKind.Standard)),
                new(S["Mileage: a distance at the mileage rate"], nameof(ExpenseCategoryKind.Mileage)),
                new(S["Per diem: days at the daily allowance"], nameof(ExpenseCategoryKind.PerDiem)),
            ];
        }).Location(l => l.Zone("Content", "1").Card(_categorySource, "10"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ExpenseCategory category, UpdateEditorContext context)
    {
        var model = new ExpenseCategoryViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        category.Name = model.Name?.Trim();
        category.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        category.Kind = model.Kind;
        category.GlCode = model.GlCode;
        category.TaxCategoryCode = string.IsNullOrWhiteSpace(model.TaxCategoryCode) ? null : model.TaxCategoryCode.Trim();
        category.BillableByDefault = model.BillableByDefault;
        category.ReceiptRequiredAbove = model.ReceiptRequiredAbove;
        category.DailyAllowance = model.DailyAllowance;
        category.MarkupPercent = model.MarkupPercent;
        category.Enabled = model.Enabled;

        return Edit(category, context);
    }
}
