using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Payroll.Navigation;

/// <summary>
/// Adds Payroll &gt; Management &gt; New hire rules.
/// </summary>
public sealed class NewHireReportingRulesAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="NewHireReportingRulesAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public NewHireReportingRulesAdminMenu(IStringLocalizer<NewHireReportingRulesAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Payroll"], S["Payroll"].PrefixPosition("6"), payroll => payroll
            .Id("payroll")
            .AddClass("payroll")
            .AddClass("icon-class-fa-solid")
            .AddClass("icon-class-fa-money-check-dollar")
            .Add(S["Management"], S["Management"].PrefixPosition("90"), management => management
                .Id("payrollManagement")
                .Add(S["New hire rules"], S["New hire rules"].PrefixPosition("45"), rules => rules
                    .Id("payrollNewHireReportingRules")
                    .Action("Index", "NewHireReportingRules", PayrollConstants.Features.Payroll)
                    .Permission(PayrollPermissions.ManagePaySetup)
                    .LocalNav())));

        return ValueTask.CompletedTask;
    }
}
