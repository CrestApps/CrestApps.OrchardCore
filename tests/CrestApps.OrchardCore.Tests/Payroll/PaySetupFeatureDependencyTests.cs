using System.Reflection;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Resources;
using OrchardCore.Modules.Manifest;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The lists of pay codes and pay schedules require the <c>list-management-ui</c> script, which only CrestApps Resources
/// defines. Workforce turns Pay Setup on without Payroll, so Pay Setup declares the dependency itself.
/// </summary>
public sealed class PaySetupFeatureDependencyTests
{
    [Fact]
    public void PaySetup_DependsOnCrestAppsResources()
    {
        // Act
        var feature = typeof(PaySetupStartup).Assembly
            .GetCustomAttributes<FeatureAttribute>()
            .Single(attribute => attribute.Id == PayrollConstants.Features.PaySetup);

        // Assert
        Assert.Contains(ResourcesConstants.Feature.Area, feature.Dependencies);
    }
}
