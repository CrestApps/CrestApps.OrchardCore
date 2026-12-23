using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Descriptor;

namespace CrestApps.OrchardCore.Banking.IntegrationTests;

/// <summary>
/// A site that sent direct deposits before ACH Origination existed: the feature turns itself on, and the settings of
/// its accounts become originators, also when the move stops halfway.
/// </summary>
[Collection(BankingSiteCollection.Name)]
public sealed class OriginSettingsUpgradeTests
{
    private const int Accounts = 30;

    private readonly BankingSiteFixture _site;

    public OriginSettingsUpgradeTests(BankingSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task ASiteWithDirectDepositOn_GetsTheFeature_AndMovesItsSettingsOnce_EvenWhenStoppedHalfway()
    {
        // Arrange: accounts with the settings, saved while nothing moves them, then a descriptor as it was before the
        // feature existed: Direct Deposit on, ACH Origination not.
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, BankingConstants.Features.Banking, DisbursementsConstants.Features.Disbursements);

        await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            for (var index = 0; index < Accounts; index++)
            {
                var account = await BankingSeed.AccountAsync(services, "Funding " + index, "90011122" + index);

                account.Put(new NachaOriginSettings
                {
                    Enabled = true,
                    ImmediateOrigin = "1123456789",
                    CompanyName = "CONTOSO LTD",
                    CompanyIdentification = "1123456789",
                    CompanyEntryDescription = "PAYROLL",
                });
                await services.GetRequiredService<IBankAccountManager>().UpdateAsync(account);
            }
        });
        await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var descriptors = services.GetRequiredService<IShellDescriptorManager>();
            var descriptor = await descriptors.GetShellDescriptorAsync();

            await descriptors.UpdateShellDescriptorAsync(descriptor.SerialNumber, [.. descriptor.Features, new global::OrchardCore.Environment.Shell.Descriptor.Models.ShellFeature(DisbursementsConstants.Features.DirectDeposit)]);
        });

        // Act: the site starts, and answers a few requests.
        await _site.Host.ShellHost.ReloadShellContextAsync(_site.Host.GetSettings(tenant.Name));
        using var client = await _site.Host.CreateClientAsync(tenant.BaseAddress, cancellationToken: TestContext.Current.CancellationToken);
        var isOn = false;

        for (var attempt = 0; attempt < 40 && !isOn; attempt++)
        {
            using (await client.GetAsync("Login", TestContext.Current.CancellationToken))
            {
            }

            isOn = await _site.Host.InTenantAsync(tenant.Name, async services => (await services.GetRequiredService<IShellDescriptorManager>().GetShellDescriptorAsync()).Features.Any(feature => feature.Id == AchOriginationConstants.Features.AchOrigination));

            if (!isOn)
            {
                await Task.Delay(250, TestContext.Current.CancellationToken);
            }
        }

        Assert.True(isOn, "ACH Origination was not turned on.");

        var pending = await _site.Host.InTenantAsync(tenant.Name, services => services.GetRequiredService<ResumableSteps>().IsPendingAsync(NachaOriginSettingsUpgradeStep.StepName));

        // The first run moves some and the site stops; the next, in a new shell, moves the rest.
        await RunStepAsync(tenant.Name);
        var afterFirst = await ProfilesAsync(tenant.Name);
        await _site.Host.ShellHost.ReloadShellContextAsync(_site.Host.GetSettings(tenant.Name));
        await RunStepAsync(tenant.Name);
        await RunStepAsync(tenant.Name);
        var after = await ProfilesAsync(tenant.Name);

        // Assert
        Assert.True(pending);
        Assert.Equal(25, afterFirst.Count);
        Assert.Equal(Accounts, after.Count);
        Assert.Equal(Accounts, after.Select(profile => profile.BankAccountId).Distinct().Count());
        await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            Assert.False(await services.GetRequiredService<ResumableSteps>().IsPendingAsync(NachaOriginSettingsUpgradeStep.StepName));

            foreach (var account in await services.GetRequiredService<IBankAccountManager>().GetAllAsync())
            {
                Assert.False(NachaOriginSettingsUpgrade.IsNeeded(account));
            }
        });
    }

    private Task<int> RunStepAsync(string tenantName)
        => _site.Host.InTenantAsync(tenantName, services => services.GetRequiredService<ResumableSteps>().RunPendingInScopesAsync([NachaOriginSettingsUpgradeStep.StepName], NullLogger.Instance));

    private Task<List<AchOriginatorProfile>> ProfilesAsync(string tenantName)
        => _site.Host.InTenantAsync(tenantName, async services => (await services.GetRequiredService<INamedCatalog<AchOriginatorProfile>>().GetAllAsync()).ToList());
}
