using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Payroll.Navigation;

/// <summary>
/// Adds Payroll &gt; Management &gt; Garnishment limits.
/// </summary>
public sealed class GarnishmentLimitsAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="GarnishmentLimitsAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public GarnishmentLimitsAdminMenu(IStringLocalizer<GarnishmentLimitsAdminMenu> stringLocalizer)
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
                .Add(S["Garnishment limits"], S["Garnishment limits"].PrefixPosition("40"), limits => limits
                    .Id("payrollGarnishmentLimits")
                    .Action("Index", "GarnishmentLimits", PayrollConstants.Features.Payroll)
                    .Permission(PayrollPermissions.ManagePaySetup)
                    .LocalNav())));

        return ValueTask.CompletedTask;
    }
}
