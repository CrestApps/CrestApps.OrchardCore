using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Expenses.Drivers;

/// <summary>
/// Shows an expense policy in its list (List and Grid layouts), and its editor.
/// </summary>
public sealed class ExpensePolicyDisplayDriver : DisplayDriver<ExpensePolicy>
{
    private static readonly LocalizationSource _policySource = LocalizationSource.Create<ExpensePolicyDisplayDriver>("Policy");

    private readonly ExpenseCategoryStore _categories;
    private readonly IRoleService _roles;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpensePolicyDisplayDriver"/> class.
    /// </summary>
    public ExpensePolicyDisplayDriver(ExpenseCategoryStore categories, IRoleService roles, IStringLocalizer<ExpensePolicyDisplayDriver> stringLocalizer)
    {
        _categories = categories;
        _roles = roles;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> DisplayAsync(ExpensePolicy policy, BuildDisplayContext context)
    {
        if (!ExpenseRows.IsRow(context))
        {
            return null;
        }

        ExpenseRows.Mark(context, policy.Name);

        var category = string.IsNullOrEmpty(policy.CategoryId) ? null : await _categories.FindByIdAsync(policy.CategoryId);

        return Combine(
            View("ExpensePolicy_Fields_SummaryAdmin", policy)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            Initialize<ExpensePolicyRowViewModel>("ExpensePolicy_Tags_SummaryAdmin", model =>
            {
                model.Policy = policy;
                model.CategoryName = category?.Name;
            })
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("ExpenseCatalog_Buttons_SummaryAdmin", policy.ItemId).Location("Actions:5"),
            View("ExpenseCatalog_ActionsMenu_SummaryAdmin", policy.ItemId).Location("ActionsMenu:10"));
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(ExpensePolicy policy, BuildEditorContext context)
        => Initialize<ExpensePolicyViewModel>("ExpensePolicyFields_Edit", async model =>
        {
            model.Name = policy.Name;
            model.Description = policy.Description;
            model.CategoryId = policy.CategoryId;
            model.RoleNames = [.. policy.RoleNames ?? []];
            model.LimitPerItem = policy.LimitPerItem;
            model.LimitPerDay = policy.LimitPerDay;
            model.ReceiptRequiredAbove = policy.ReceiptRequiredAbove;
            model.AllowedCurrencies = string.Join(", ", policy.AllowedCurrencies ?? []);
            model.Enabled = policy.Enabled;
            model.Categories =
            [
                new(S["Every category"], string.Empty),
                .. (await _categories.ListEnabledAsync()).Select(category => new SelectListItem(category.Name, category.ItemId)),
            ];
            model.Roles = [.. (await _roles.GetRoleNamesAsync()).Order(StringComparer.OrdinalIgnoreCase).Select(role => new SelectListItem(role, role))];
        }).Location(l => l.Zone("Content", "1").Card(_policySource, "10"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ExpensePolicy policy, UpdateEditorContext context)
    {
        var model = new ExpensePolicyViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        policy.Name = model.Name?.Trim();
        policy.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        policy.CategoryId = string.IsNullOrWhiteSpace(model.CategoryId) ? null : model.CategoryId;
        policy.RoleNames = [.. model.RoleNames ?? []];
        policy.LimitPerItem = model.LimitPerItem;
        policy.LimitPerDay = model.LimitPerDay;
        policy.ReceiptRequiredAbove = model.ReceiptRequiredAbove;
        policy.AllowedCurrencies = [.. (model.AllowedCurrencies ?? string.Empty).Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        policy.Enabled = model.Enabled;

        return Edit(policy, context);
    }
}
