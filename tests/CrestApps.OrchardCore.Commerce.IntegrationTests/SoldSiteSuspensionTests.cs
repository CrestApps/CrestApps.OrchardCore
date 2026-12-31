using System.Net;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// Issue 1797: a sold site goes off when its subscription stops being current and comes back with it, also when the store
/// could not save the subscription's change after it had disabled the site.
/// </summary>
public sealed class SoldSiteSuspensionTests : IClassFixture<SoldSiteFixture>
{
    private readonly SoldSiteFixture _store;

    public SoldSiteSuspensionTests(SoldSiteFixture store)
    {
        _store = store;
    }

    [Fact]
    public async Task ASoldSite_WhoseDisableWasNotSavedWithItsSubscription_ComesBackWithTheSubscription()
    {
        // Arrange: the site is off, and the store saved nothing of the request that disabled it.
        var (site, subscriptionId) = await _store.SellSiteAsync();
        await PauseWithoutSavingAsync(subscriptionId);

        Assert.Equal(SubscriptionStatus.Active, await GetStatusAsync(subscriptionId));
        Assert.Equal(HttpStatusCode.NotFound, await GetLoginPageAsync(site));
        await AssertBillingDisabledAsync(site);

        // Act
        await PauseAsync(subscriptionId);
        await ResumeAsync(subscriptionId);

        // Assert
        Assert.Equal(SubscriptionStatus.Active, await GetStatusAsync(subscriptionId));
        Assert.Equal(HttpStatusCode.OK, await GetLoginPageAsync(site));
    }

    [Fact]
    public async Task ASoldSite_AnOperatorDisabledAfterTheFailedSave_StaysOffWhenTheSubscriptionComesBack()
    {
        // Arrange
        var (site, subscriptionId) = await _store.SellSiteAsync();
        await PauseWithoutSavingAsync(subscriptionId);
        await AssertBillingDisabledAsync(site);
        await _store.Host.ShellHost.UpdateShellSettingsAsync(_store.Host.GetSettings(site.Name).AsRunning());
        await _store.Host.ShellHost.UpdateShellSettingsAsync(_store.Host.GetSettings(site.Name).AsDisabled());

        // The mark still names the version billing gave the settings, and they have another one now.
        var changed = _store.Host.GetSettings(site.Name);
        Assert.NotNull(changed[SubscriptionConstants.SuspendedBySubscriptionSetting]);
        Assert.NotEqual(changed.VersionId, changed[SubscriptionConstants.SuspendedBySubscriptionSetting]);

        // Act
        await PauseAsync(subscriptionId);
        await ResumeAsync(subscriptionId);

        // Assert
        Assert.Equal(SubscriptionStatus.Active, await GetStatusAsync(subscriptionId));
        Assert.Equal(HttpStatusCode.NotFound, await GetLoginPageAsync(site));
    }

    private Task PauseAsync(string subscriptionId)
        => _store.InStoreAsync(services => services.GetRequiredService<ISubscriptionLifecycleService>().PauseAsync(subscriptionId, "Paused by a test.", TestContext.Current.CancellationToken));

    private Task ResumeAsync(string subscriptionId)
        => _store.InStoreAsync(services => services.GetRequiredService<ISubscriptionLifecycleService>().ResumeAsync(subscriptionId, TestContext.Current.CancellationToken));

    // A request that ends in an error saves nothing it changed in the database.
    private async Task PauseWithoutSavingAsync(string subscriptionId)
        => await Assert.ThrowsAsync<IOException>(() => _store.InStoreAsync(async services =>
        {
            await services.GetRequiredService<ISubscriptionLifecycleService>().PauseAsync(subscriptionId, "Paused by a test.", TestContext.Current.CancellationToken);

            throw new IOException("The database is full.");
        }));

    private async Task<SubscriptionStatus?> GetStatusAsync(string subscriptionId)
        => await _store.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
            (await services.GetRequiredService<ISubscriptionManager>().FindByIdAsync(subscriptionId, TestContext.Current.CancellationToken))?.Status);

    private async Task<HttpStatusCode> GetLoginPageAsync(TestTenant site)
    {
        using var client = await _store.Host.CreateClientAsync(site.BaseAddress, cancellationToken: TestContext.Current.CancellationToken);
        using var response = await client.GetAsync("Login", TestContext.Current.CancellationToken);

        return response.StatusCode;
    }

    // The settings the store works with were reloaded, and they and the tenant's files, which a restarted server reads,
    // hold the version the mark names.
    private async Task AssertBillingDisabledAsync(TestTenant site)
    {
        using var stored = (await _store.Host.Services.GetRequiredService<IShellSettingsManager>().LoadSettingsAsync(site.Name)).AsDisposable();

        foreach (var settings in new[] { _store.Host.GetSettings(site.Name), stored })
        {
            Assert.True(settings.IsDisabled());
            Assert.NotNull(settings.VersionId);
            Assert.Equal(settings.VersionId, settings[SubscriptionConstants.SuspendedBySubscriptionSetting]);
        }

        Assert.Equal(stored.VersionId, _store.Host.GetSettings(site.Name).VersionId);
    }
}
