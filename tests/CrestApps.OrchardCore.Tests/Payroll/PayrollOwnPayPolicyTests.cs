using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Payroll;

public sealed class PayrollOwnPayPolicyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AllowsChangingOwnPay_FollowsPayrollsAllowChangingOwnPaySetting(bool allowed)
    {
        // Arrange
        var site = new SiteSettings();
        site.Put(new PayrollSettings { AllowChangingOwnPay = allowed });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        // Act
        var result = await new PayrollOwnPayPolicy(siteService.Object).AllowsChangingOwnPayAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(allowed, result);
    }

    [Fact]
    public void PayrollStartup_RegistersThePolicyForTheStaffPayCardAndTool()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        new PayrollStartup().ConfigureServices(services);

        // Assert
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IStaffOwnPayPolicy) && descriptor.ImplementationType == typeof(PayrollOwnPayPolicy));
    }
}
