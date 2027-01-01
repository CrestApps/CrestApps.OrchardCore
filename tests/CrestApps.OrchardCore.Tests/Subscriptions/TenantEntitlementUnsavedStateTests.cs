using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Extensions;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Models;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// Issue 1799: billing changes the settings the shell host holds before it saves them. When that save failed, the site ran
/// on as stored while the store took it for disabled, so billing's next try found nothing to do; and the other way round, a
/// site whose customer paid stayed off. These tests use Orchard Core's real <see cref="ShellHost"/>.
/// </summary>
public sealed class TenantEntitlementUnsavedStateTests
{
    private readonly InMemoryShellSettingsManager _stored = new();
    private readonly ShellHost _shells;
    private readonly TenantSubscriptionEntitlementApplier _applier;

    public TenantEntitlementUnsavedStateTests()
    {
        _shells = new ShellHost(_stored, Mock.Of<IShellContextFactory>(), new RunningShellTable(), Mock.Of<IExtensionManager>(), NullLogger<ShellHost>.Instance);
        _applier = new TenantSubscriptionEntitlementApplier(
            _shells,
            _stored,
            new ShellSettings { Name = ShellSettings.DefaultShellName },
            new InMemoryTenantProvisioningJobStore(new TenantProvisioningJob { ItemId = "job-1", TenantName = "Shop1", SubscriptionId = "sub-1", Status = TenantProvisioningStatus.Succeeded }),
            NullLogger<TenantSubscriptionEntitlementApplier>.Instance);
    }

    [Fact]
    public async Task RevokeAsync_WhenTheDisableCouldNotBeSaved_IsDoneByTheNextTry()
    {
        // Arrange
        await _shells.UpdateShellSettingsAsync(new ShellSettings { Name = "Shop1", RequestUrlHost = "shop1.example.net" }.AsRunning());
        _stored.SaveError = new IOException("The disk is full.");

        // Act 1
        await Assert.ThrowsAsync<IOException>(() => _applier.RevokeAsync(Context(SubscriptionStatus.Expired)));

        // Assert 1: the store knows what is stored.
        Assert.Equal((TenantState.Running, TenantState.Running), (HeldState(), _stored.Saved["Shop1"].State));

        // Act 2
        _stored.SaveError = null;
        await _applier.RevokeAsync(Context(SubscriptionStatus.Expired));

        // Assert 2
        Assert.Equal((TenantState.Disabled, TenantState.Disabled), (HeldState(), _stored.Saved["Shop1"].State));
    }

    [Fact]
    public async Task ApplyAsync_WhenTheEnableCouldNotBeSaved_IsDoneByTheNextTry()
    {
        // Arrange
        await _shells.UpdateShellSettingsAsync(new ShellSettings { Name = "Shop1", RequestUrlHost = "shop1.example.net" }.AsRunning());
        await _applier.RevokeAsync(Context(SubscriptionStatus.PastDue));
        _stored.SaveError = new IOException("The disk is full.");

        // Act 1
        await Assert.ThrowsAsync<IOException>(() => _applier.ApplyAsync(Context(SubscriptionStatus.Active)));

        // Assert 1
        Assert.Equal((TenantState.Disabled, TenantState.Disabled), (HeldState(), _stored.Saved["Shop1"].State));

        // Act 2
        _stored.SaveError = null;
        await _applier.ApplyAsync(Context(SubscriptionStatus.Active));

        // Assert 2
        Assert.Equal((TenantState.Running, TenantState.Running), (HeldState(), _stored.Saved["Shop1"].State));
    }

    private TenantState HeldState()
    {
        Assert.True(_shells.TryGetSettings("Shop1", out var site));

        return site.State;
    }

    private static SubscriptionEntitlementContext Context(SubscriptionStatus status)
        => new(
            new Subscription { ItemId = "sub-1", Status = status },
            new SubscriptionEntitlement
            {
                Kind = SubscriptionConstants.EntitlementKinds.Tenant,
                Value = "Shop1",
                Data = new Dictionary<string, string> { [SubscriptionConstants.EntitlementData.ProvisioningJobId] = "job-1" },
            });
}
