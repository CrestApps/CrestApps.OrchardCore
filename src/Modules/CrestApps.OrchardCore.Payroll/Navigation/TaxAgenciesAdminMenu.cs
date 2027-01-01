using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Payroll.Navigation;

/// <summary>
/// Adds Payroll &gt; Management &gt; Tax agencies and Tax holidays.
/// </summary>
public sealed class TaxAgenciesAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxAgenciesAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxAgenciesAdminMenu(IStringLocalizer<TaxAgenciesAdminMenu> stringLocalizer)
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
                .Add(S["Tax agencies"], S["Tax agencies"].PrefixPosition("30"), agencies => agencies
                    .Id("payrollTaxAgencies")
                    .Action("Index", "TaxAgencies", PayrollConstants.Features.Payroll)
                    .Permission(PayrollPermissions.ManagePaySetup)
                    .LocalNav())
                .Add(S["Tax holidays"], S["Tax holidays"].PrefixPosition("35"), holidays => holidays
                    .Id("payrollTaxHolidays")
                    .Action("Index", "TaxHolidays", PayrollConstants.Features.Payroll)
                    .Permission(PayrollPermissions.ManagePaySetup)
                    .LocalNav())));

        return ValueTask.CompletedTask;
    }
}
