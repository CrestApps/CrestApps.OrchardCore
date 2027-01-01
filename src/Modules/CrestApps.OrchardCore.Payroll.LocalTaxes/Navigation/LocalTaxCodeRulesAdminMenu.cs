using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Navigation;

/// <summary>
/// Adds Payroll &gt; Management &gt; Local tax codes.
/// </summary>
public sealed class LocalTaxCodeRulesAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="LocalTaxCodeRulesAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public LocalTaxCodeRulesAdminMenu(IStringLocalizer<LocalTaxCodeRulesAdminMenu> stringLocalizer)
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
                .Add(S["Local tax codes"], S["Local tax codes"].PrefixPosition("80"), rules => rules
                    .Id("payrollLocalTaxCodeRules")
                    .Action("Index", "LocalTaxCodeRules", LocalTaxesConstants.Feature)
                    .Permission(PayrollPermissions.ManagePaySetup)
                    .LocalNav())));

        return ValueTask.CompletedTask;
    }
}
