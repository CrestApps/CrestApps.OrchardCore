using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Expenses.Drivers;

/// <summary>
/// The row zones every Expenses catalog list shares.
/// </summary>
internal static class ExpenseRows
{
    public static void Mark(BuildDisplayContext context, string filterValue)
    {
        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = (filterValue ?? string.Empty).ToLowerInvariant();
        }
    }

    public static bool IsRow(BuildDisplayContext context)
        => context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid;
}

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

/// <summary>
/// An expense policy in its list, with its category's name.
/// </summary>
public class ExpensePolicyRowViewModel
{
    /// <summary>Gets or sets the policy.</summary>
    public ExpensePolicy Policy { get; set; }

    /// <summary>Gets or sets its category's name, or <see langword="null"/> for every category.</summary>
    public string CategoryName { get; set; }
}

/// <summary>
/// Shows a mileage rate in its list (List and Grid layouts), and its editor.
/// </summary>
public sealed class MileageRateDisplayDriver : DisplayDriver<MileageRate>
{
    private static readonly LocalizationSource _mileageRateSource = LocalizationSource.Create<MileageRateDisplayDriver>("Mileage rate");

    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MileageRateDisplayDriver"/> class.
    /// </summary>
    public MileageRateDisplayDriver(ILocalClock localClock, IStringLocalizer<MileageRateDisplayDriver> stringLocalizer)
    {
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(MileageRate rate, BuildDisplayContext context)
    {
        if (!ExpenseRows.IsRow(context))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        ExpenseRows.Mark(context, rate.Name);

        return CombineAsync(
            View("MileageRate_Fields_SummaryAdmin", rate)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("MileageRate_Tags_SummaryAdmin", rate)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("ExpenseCatalog_Buttons_SummaryAdmin", rate.ItemId).Location("Actions:5"),
            View("ExpenseCatalog_ActionsMenu_SummaryAdmin", rate.ItemId).Location("ActionsMenu:10"));
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(MileageRate rate, BuildEditorContext context)
        => Initialize<MileageRateViewModel>("MileageRateFields_Edit", async model =>
        {
            model.Name = rate.Name;
            model.EffectiveFrom = rate.EffectiveFrom == default ? DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime) : rate.EffectiveFrom;
            model.RatePerUnit = rate.RatePerUnit;
            model.Unit = rate.Unit;
            model.Currency = rate.Currency;
        }).Location(l => l.Zone("Content", "1").Card(_mileageRateSource, "10"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(MileageRate rate, UpdateEditorContext context)
    {
        var model = new MileageRateViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        rate.Name = model.Name?.Trim();
        rate.EffectiveFrom = model.EffectiveFrom;
        rate.RatePerUnit = model.RatePerUnit;
        rate.Unit = model.Unit;
        rate.Currency = model.Currency;

        return Edit(rate, context);
    }
}

/// <summary>
/// Formats amounts for the Expenses pages.
/// </summary>
internal static class ExpenseFormat
{
    public static string Amount(decimal amount, string currency)
        => string.IsNullOrEmpty(currency)
            ? CurrencyScale.FormatForDisplay(amount, null)
            : $"{CurrencyScale.FormatForDisplay(amount, currency)} {currency}";
}
