using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Expenses.Navigation;

/// <summary>
/// Adds My Work &gt; Expenses for the people who spend, Content &gt; Expenses (the reports, categories, policies and
/// mileage rates, shared records under Content per decision D-16) and Settings &gt; Expenses.
/// </summary>
public sealed class ExpensesAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _settingsRouteValues = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", ExpensesConstants.SettingsGroupId },
    };

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpensesAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ExpensesAdminMenu(IStringLocalizer<ExpensesAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        // Merged with Workforce's My Work menu when it is on (the same text and id).
        builder.Add(S["My work"], S["My work"].PrefixPosition("1"), myWork => myWork
            .Id("myWork")
            .AddClass("my-work")
            .AddClass("icon-class-fa-solid")
            .AddClass("icon-class-fa-user-clock")
            .Permission(ExpensesPermissions.SubmitExpenses)
            .Add(S["Expenses"], S["Expenses"].PrefixPosition("75"), expenses => expenses
                .Id("myWorkExpenses")
                .Action("Mine", "ExpenseReports", ExpensesConstants.Features.Expenses)
                .Permission(ExpensesPermissions.SubmitExpenses)
                .LocalNav()));

        builder.Add(S["Content"], NavigationConstants.AdminMenuContentPosition, content => content
            .AddClass("content")
            .Id("content")
            .Add(S["Expenses"], S["Expenses"].PrefixPosition(), expenses => expenses
                .Id("expenses")
                .Add(S["Expense reports"], S["Expense reports"].PrefixPosition("1"), reports => reports
                    .Id("expenseReports")
                    .Action("Index", "ExpenseReports", ExpensesConstants.Features.Expenses)
                    .Permission(ExpensesPermissions.ViewAllExpenses)
                    .LocalNav())
                .Add(S["Categories"], S["Categories"].PrefixPosition("2"), categories => categories
                    .Id("expenseCategories")
                    .Action("Index", "ExpenseCategories", ExpensesConstants.Features.Expenses)
                    .Permission(ExpensesPermissions.ManageExpensePolicies)
                    .LocalNav())
                .Add(S["Policies"], S["Policies"].PrefixPosition("3"), policies => policies
                    .Id("expensePolicies")
                    .Action("Index", "ExpensePolicies", ExpensesConstants.Features.Expenses)
                    .Permission(ExpensesPermissions.ManageExpensePolicies)
                    .LocalNav())
                .Add(S["Mileage rates"], S["Mileage rates"].PrefixPosition("4"), rates => rates
                    .Id("mileageRates")
                    .Action("Index", "MileageRates", ExpensesConstants.Features.Expenses)
                    .Permission(ExpensesPermissions.ManageExpensePolicies)
                    .LocalNav())));

        builder.Add(S["Settings"], settings => settings
            .Add(S["Expenses"], S["Expenses"].PrefixPosition(), expenses => expenses
                .Id("expenseSettings")
                .Action("Index", "Admin", _settingsRouteValues)
                .Permission(ExpensesPermissions.ManageExpensePolicies)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
