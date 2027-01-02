using System.Reflection;
using CrestApps.OrchardCore.Banking;
using CrestApps.OrchardCore.Banking.Checks;
using CrestApps.OrchardCore.Banking.Checks.Navigation;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.BankDebits;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Navigation;
using CrestApps.OrchardCore.Banking.EftOrigination;
using CrestApps.OrchardCore.Banking.EftOrigination.Navigation;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using OrchardCore.Modules.Manifest;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Tests.Banking;

/// <summary>
/// Banking is one module with several features: its pages are one MVC area, and Payroll owns no banking feature.
/// </summary>
public sealed class BankingModuleTests
{
    [Fact]
    public async Task EveryBankingMenuItem_RoutesToTheBankingModule()
    {
        var builder = new NavigationBuilder();

        await new ChecksAdminMenu(new PassThroughStringLocalizer<ChecksAdminMenu>()).BuildNavigationAsync(NavigationConstants.AdminId, builder);
        await new DisbursementsAdminMenu(new PassThroughStringLocalizer<DisbursementsAdminMenu>()).BuildNavigationAsync(NavigationConstants.AdminId, builder);

        await new EftOriginationAdminMenu(new PassThroughStringLocalizer<EftOriginationAdminMenu>()).BuildNavigationAsync(NavigationConstants.AdminId, builder);

        var routed = Flatten(builder.Build()).Where(item => item.RouteValues?.ContainsKey("area") == true).ToList();

        // The area is the module's name: a feature id (CrestApps.OrchardCore.Banking.Checks) is no area.
        Assert.Equal(5, routed.Count);
        Assert.All(routed, item => Assert.Equal("CrestApps.OrchardCore.Banking", item.RouteValues["area"]));
    }

    [Fact]
    public void BankingModule_HasOnlyFinanceFeatures_AndPayrollNone()
    {
        var banking = typeof(global::CrestApps.OrchardCore.Banking.Startup).Assembly.GetCustomAttributes<FeatureAttribute>().Where(feature => feature.GetType() == typeof(FeatureAttribute)).ToDictionary(feature => feature.Id);

        Assert.Equal(
            [(BankingConstants.Features.Banking, "Bank Accounts"), (ChecksConstants.Features.Checks, "Checks"), (DisbursementsConstants.Features.Disbursements, "Disbursements"), (AchOriginationConstants.Features.AchOrigination, "ACH Origination"), (DisbursementsConstants.Features.DirectDeposit, "Direct Deposit"), (EftOriginationConstants.Features.EftOrigination, "EFT Origination"), (BankDebitsConstants.Features.BankDebits, "Bank Debits")],
            banking.Values.Select(feature => (feature.Id, feature.Name)));
        Assert.All(banking.Values, feature => Assert.Equal("Finance", feature.Category));
        Assert.Equal(["CrestApps.OrchardCore.Banking.Checks", "CrestApps.OrchardCore.Banking.Disbursements", "CrestApps.OrchardCore.Banking.DirectDeposit"], [ChecksConstants.Features.Checks, DisbursementsConstants.Features.Disbursements, DisbursementsConstants.Features.DirectDeposit]);

        var payroll = typeof(global::CrestApps.OrchardCore.Payroll.PaySetupStartup).Assembly.GetCustomAttributes<FeatureAttribute>().Select(feature => feature.Id).ToList();

        Assert.DoesNotContain("CrestApps.OrchardCore.Payroll.DirectDeposit", payroll);
        Assert.DoesNotContain("CrestApps.OrchardCore.Payroll.Checks", payroll);
    }

    [Fact]
    public void EveryControllerOfAnotherFeature_BelongsToItsFeature()
    {
        // Without [Feature], Orchard puts a controller in the module's base feature (Bank Accounts),
        // so its pages answered while Checks or Disbursements was off.
        var controllers = typeof(global::CrestApps.OrchardCore.Banking.Startup).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(Microsoft.AspNetCore.Mvc.ControllerBase).IsAssignableFrom(type))
            .Where(type => type.Namespace != "CrestApps.OrchardCore.Banking.Controllers")
            .ToList();

        Assert.Equal(9, controllers.Count);
        Assert.All(controllers, controller =>
        {
            var feature = controller.GetCustomAttribute<global::OrchardCore.Modules.FeatureAttribute>();

            Assert.True(feature is not null, $"{controller.Name} has no [Feature].");
            Assert.Equal(
                controller.Namespace.Contains(".Checks.", StringComparison.Ordinal)
                    ? ChecksConstants.Features.Checks
                    : controller.Namespace.Contains(".BankDebits.", StringComparison.Ordinal)
                    ? BankDebitsConstants.Features.BankDebits
                    : controller.Namespace.Contains(".EftOrigination.", StringComparison.Ordinal)
                    ? EftOriginationConstants.Features.EftOrigination
                    : controller.Namespace.Contains(".AchOrigination.", StringComparison.Ordinal) ? AchOriginationConstants.Features.AchOrigination : DisbursementsConstants.Features.Disbursements,
                feature.FeatureName);
        });
    }

    private static IEnumerable<MenuItem> Flatten(IEnumerable<MenuItem> items)
        => items.SelectMany(item => new[] { item }.Concat(Flatten(item.Items ?? [])));
}
