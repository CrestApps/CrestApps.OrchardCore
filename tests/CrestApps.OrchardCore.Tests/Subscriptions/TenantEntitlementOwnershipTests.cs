using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Handlers;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Extensions;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// Final security review (Lows), against Orchard Core's real <see cref="ShellHost"/>: an old subscription could disable
/// the site of whoever bought its name after the first site was removed, and a subscriber could switch back on a site an
/// operator had disabled, by pressing Cancel at period end, which keeps the agreement current.
/// </summary>
public sealed class TenantEntitlementOwnershipTests
{
    private static readonly DateTime _now = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task RevokeAsync_AfterTheNameWasSoldAgain_LeavesTheNewSiteRunning()
    {
        var host = await Host.CreateAsync(TenantState.Running,
            new TenantProvisioningJob { ItemId = "job-old", TenantName = "Shop1", SubscriptionId = "sub-old", Status = TenantProvisioningStatus.Succeeded, CreatedUtc = _now.AddYears(-1) },
            new TenantProvisioningJob { ItemId = "job-new", TenantName = "Shop1", SubscriptionId = "sub-new", Status = TenantProvisioningStatus.Succeeded, CreatedUtc = _now });

        await host.Applier.RevokeAsync(Context("sub-old", "job-old", tenantId: null));

        Assert.True(host.Shells.TryGetSettings("Shop1", out var site));
        Assert.Equal(TenantState.Running, site.State);
    }

    [Fact]
    public async Task RevokeAsync_ForAnotherTenantId_LeavesTheSiteRunning()
    {
        var host = await Host.CreateAsync(TenantState.Running,
            new TenantProvisioningJob { ItemId = "job-1", TenantName = "Shop1", SubscriptionId = "sub-1", Status = TenantProvisioningStatus.Succeeded, CreatedUtc = _now });

        await host.Applier.RevokeAsync(Context("sub-1", "job-1", tenantId: "a-removed-tenant"));

        Assert.True(host.Shells.TryGetSettings("Shop1", out var site));
        Assert.Equal(TenantState.Running, site.State);
    }

    [Fact]
    public async Task ApplyAsync_ASiteAnOperatorDisabled_StaysDisabled()
    {
        var host = await Host.CreateAsync(TenantState.Disabled,
            new TenantProvisioningJob { ItemId = "job-1", TenantName = "Shop1", SubscriptionId = "sub-1", Status = TenantProvisioningStatus.Succeeded, CreatedUtc = _now });

        await host.Applier.ApplyAsync(Context("sub-1", "job-1", tenantId: null));

        Assert.True(host.Shells.TryGetSettings("Shop1", out var site));
        Assert.Equal(TenantState.Disabled, site.State);
    }

    /// <summary>
    /// A site disabled before the upgrade doesn't say who disabled it, so paying for its subscription, recorded with only the
    /// site's name, doesn't switch it on. The operator may have taken it down for good.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_ASiteDisabledBeforeTheUpgrade_StaysDisabled()
    {
        // Arrange
        var host = await Host.CreateAsync(TenantState.Disabled,
            new TenantProvisioningJob { ItemId = "job-1", TenantName = "Shop1", SubscriptionId = "sub-1", Status = TenantProvisioningStatus.Succeeded, CreatedUtc = _now });

        // Act
        await host.Applier.ApplyAsync(Context("sub-1", jobId: null, tenantId: null));

        // Assert
        Assert.True(host.Shells.TryGetSettings("Shop1", out var site));
        Assert.Equal(TenantState.Disabled, site.State);
        Assert.Null(site[SubscriptionConstants.SuspendedBySubscriptionSetting]);
    }

    [Fact]
    public async Task ApplyAsync_ASiteBillingDisabled_RunsAgain()
    {
        var host = await Host.CreateAsync(TenantState.Running,
            new TenantProvisioningJob { ItemId = "job-1", TenantName = "Shop1", SubscriptionId = "sub-1", Status = TenantProvisioningStatus.Succeeded, CreatedUtc = _now });

        await host.Applier.RevokeAsync(Context("sub-1", "job-1", tenantId: null));
        Assert.True(host.Shells.TryGetSettings("Shop1", out var suspended));
        Assert.Equal(TenantState.Disabled, suspended.State);

        await host.Applier.ApplyAsync(Context("sub-1", "job-1", tenantId: null));

        Assert.True(host.Shells.TryGetSettings("Shop1", out var site));
        Assert.Equal(TenantState.Running, site.State);
    }

    /// <summary>
    /// Selling-sites Mild (fix verification): the newest job for the name was looked up with the name as the entitlement
    /// spelled it, which SQLite and PostgreSQL compare exactly, while Orchard's shell host finds a tenant without case. An
    /// old subscription for "shop1" then disabled the site sold since as "Shop1".
    /// </summary>
    [Fact]
    public async Task RevokeAsync_AfterTheNameWasSoldAgainInAnotherCase_LeavesTheNewSiteRunning()
    {
        var host = await Host.CreateAsync(TenantState.Running,
            new TenantProvisioningJob { ItemId = "job-old", TenantName = "shop1", SubscriptionId = "sub-old", Status = TenantProvisioningStatus.Succeeded, CreatedUtc = _now.AddYears(-1) },
            new TenantProvisioningJob { ItemId = "job-new", TenantName = "Shop1", SubscriptionId = "sub-new", Status = TenantProvisioningStatus.Succeeded, CreatedUtc = _now });

        await host.Applier.RevokeAsync(Context("sub-old", "job-old", tenantId: null, tenantName: "shop1"));

        Assert.True(host.Shells.TryGetSettings("Shop1", out var site));
        Assert.Equal(TenantState.Running, site.State);
    }

    /// <summary>
    /// The same, for an entitlement recorded before it carried its job.
    /// </summary>
    [Fact]
    public async Task RevokeAsync_ALegacyEntitlement_AfterTheNameWasSoldAgainInAnotherCase_LeavesTheNewSiteRunning()
    {
        var host = await Host.CreateAsync(TenantState.Running,
            new TenantProvisioningJob { ItemId = "job-old", TenantName = "shop1", SubscriptionId = "sub-old", Status = TenantProvisioningStatus.Succeeded, CreatedUtc = _now.AddYears(-1) },
            new TenantProvisioningJob { ItemId = "job-new", TenantName = "Shop1", SubscriptionId = "sub-new", Status = TenantProvisioningStatus.Succeeded, CreatedUtc = _now });

        await host.Applier.RevokeAsync(Context("sub-old", jobId: null, tenantId: null, tenantName: "shop1"));

        Assert.True(host.Shells.TryGetSettings("Shop1", out var site));
        Assert.Equal(TenantState.Running, site.State);
    }

    /// <summary>
    /// Selling-sites Mild (fix verification): billing disabled the site and marked it; the operator switched it back on by
    /// hand, and the mark stayed. When the operator later disabled it for abuse, the buyer's cancel at period end found the
    /// old mark and switched the site on again. The mark is cleared whenever the applier finds the site running.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_ASiteRunningWithAStaleBillingMark_ClearsIt_SoAnOperatorsLaterDisableHolds()
    {
        var host = await Host.CreateAsync(TenantState.Running, suspendedByBilling: true,
            new TenantProvisioningJob { ItemId = "job-1", TenantName = "Shop1", SubscriptionId = "sub-1", Status = TenantProvisioningStatus.Succeeded, CreatedUtc = _now });

        await host.Applier.ApplyAsync(Context("sub-1", "job-1", tenantId: null));

        Assert.True(host.Shells.TryGetSettings("Shop1", out var running));
        Assert.Null(running[SubscriptionConstants.SuspendedBySubscriptionSetting]);

        // The operator disables the site for abuse.
        running.State = TenantState.Disabled;
        await host.Shells.UpdateShellSettingsAsync(running);

        await host.Applier.ApplyAsync(Context("sub-1", "job-1", tenantId: null));

        Assert.True(host.Shells.TryGetSettings("Shop1", out var site));
        Assert.Equal(TenantState.Disabled, site.State);
    }

    /// <summary>
    /// Selling-sites Mild (third fix verification): billing disabled the site; the operator switched it on by hand while
    /// the subscription was still not current, so the applier never found it running with the mark; the operator later
    /// disabled it for abuse. When the subscription became current, the old mark switched the site on again. Billing now
    /// records the tenant's version when it disables the site, and switches it back on only while that is unchanged.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_ASiteTheOperatorChangedAfterBillingDisabledIt_StaysDisabled()
    {
        var host = await Host.CreateAsync(TenantState.Running,
            new TenantProvisioningJob { ItemId = "job-1", TenantName = "Shop1", SubscriptionId = "sub-1", Status = TenantProvisioningStatus.Succeeded, CreatedUtc = _now });

        await host.Applier.RevokeAsync(Context("sub-1", "job-1", tenantId: null));

        // The operator switches the site on by hand, and later disables it for abuse.
        Assert.True(host.Shells.TryGetSettings("Shop1", out var site));
        site.State = TenantState.Running;
        await host.Shells.UpdateShellSettingsAsync(site);
        site.State = TenantState.Disabled;
        await host.Shells.UpdateShellSettingsAsync(site);

        await host.Applier.ApplyAsync(Context("sub-1", "job-1", tenantId: null));

        Assert.True(host.Shells.TryGetSettings("Shop1", out var after));
        Assert.Equal(TenantState.Disabled, after.State);
    }

    /// <summary>
    /// Billing kept the version it disabled a site with on the site's job, and marked the site "true", before the version
    /// moved into the mark. Such a site still comes back when its subscription does, and only while nobody changed it.
    /// </summary>
    [Theory]
    [InlineData(false, TenantState.Running)]
    [InlineData(true, TenantState.Disabled)]
    public async Task ApplyAsync_ASiteDisabledWhileTheVersionWasKeptOnItsJob_RunsAgainUnlessItWasChanged(bool changedByTheOperator, TenantState expected)
    {
        // Arrange
        var job = new TenantProvisioningJob { ItemId = "job-1", TenantName = "Shop1", SubscriptionId = "sub-1", Status = TenantProvisioningStatus.Succeeded, CreatedUtc = _now };
        var host = await Host.CreateAsync(TenantState.Disabled, suspendedByBilling: true, job);
        Assert.True(host.Shells.TryGetSettings("Shop1", out var disabled));
        job.SuspendedTenantVersionId = disabled.VersionId;

        if (changedByTheOperator)
        {
            await host.Shells.UpdateShellSettingsAsync(disabled.AsRunning());
            Assert.True(host.Shells.TryGetSettings("Shop1", out var enabled));
            await host.Shells.UpdateShellSettingsAsync(enabled.AsDisabled());
        }

        // Act
        await host.Applier.ApplyAsync(Context("sub-1", "job-1", tenantId: null));

        // Assert
        Assert.True(host.Shells.TryGetSettings("Shop1", out var site));
        Assert.Equal(expected, site.State);
    }

    /// <summary>
    /// A site can run for a while before its job is recorded as created, and its subscription can stop being current
    /// meanwhile. Billing leaves the site alone until then. Told about the subscription again once the job is recorded, it
    /// disables and marks the site like any other, and a payment brings it back.
    /// </summary>
    [Theory]
    [InlineData(SubscriptionStatus.PastDue)]
    [InlineData(SubscriptionStatus.Canceled)]
    [InlineData(SubscriptionStatus.Expired)]
    public async Task ChangedAsync_ASiteWhoseJobWasRecordedLate_IsDisabledWithItsSubscription_AndComesBackWithIt(SubscriptionStatus endedStatus)
    {
        // Arrange: the grace period and the paid period are over, and the job isn't recorded as created yet.
        var job = new TenantProvisioningJob { ItemId = "job-1", TenantName = "Shop1", SubscriptionId = "sub-1", Status = TenantProvisioningStatus.Failed, CreatedUtc = _now };
        var host = await Host.CreateAsync(TenantState.Running, job);
        var subscription = new Subscription
        {
            ItemId = "sub-1",
            Status = endedStatus,
            GraceEndsUtc = _now.AddDays(-1),
            CurrentPeriodEndUtc = _now.AddDays(-8),
            Entitlements = [Context("sub-1", "job-1", tenantId: null).Entitlement],
        };
        var billing = new EntitlementSubscriptionLifecycleHandler([host.Applier], Mock.Of<IClock>(clock => clock.UtcNow == _now), NullLogger<EntitlementSubscriptionLifecycleHandler>.Instance);

        await billing.ChangedAsync(new SubscriptionLifecycleContext(subscription, subscription.Status));
        AssertSite(TenantState.Running, isMarked: false);

        // Act 1
        job.Status = TenantProvisioningStatus.Succeeded;
        await billing.ChangedAsync(new SubscriptionLifecycleContext(subscription, subscription.Status));

        // Assert 1
        AssertSite(TenantState.Disabled, isMarked: true);

        // Act 2
        subscription.Status = SubscriptionStatus.Active;
        await billing.ChangedAsync(new SubscriptionLifecycleContext(subscription, endedStatus));

        // Assert 2
        AssertSite(TenantState.Running, isMarked: false);

        void AssertSite(TenantState state, bool isMarked)
        {
            Assert.True(host.Shells.TryGetSettings("Shop1", out var site));
            Assert.Equal(state, site.State);
            Assert.Equal(isMarked ? site.VersionId : null, site[SubscriptionConstants.SuspendedBySubscriptionSetting]);
        }
    }

    private static SubscriptionEntitlementContext Context(string subscriptionId, string jobId, string tenantId, string tenantName = "Shop1")
    {
        var data = new Dictionary<string, string>();

        if (jobId is not null)
        {
            data[SubscriptionConstants.EntitlementData.ProvisioningJobId] = jobId;
        }

        if (tenantId is not null)
        {
            data[SubscriptionConstants.EntitlementData.TenantId] = tenantId;
        }

        return new SubscriptionEntitlementContext(
            new Subscription { ItemId = subscriptionId, Status = SubscriptionStatus.Canceled },
            new SubscriptionEntitlement { Kind = SubscriptionConstants.EntitlementKinds.Tenant, Value = tenantName, Data = data });
    }

    private sealed class Host
    {
        public ShellHost Shells { get; private init; }

        public TenantSubscriptionEntitlementApplier Applier { get; private init; }

        public static Task<Host> CreateAsync(TenantState siteState, params TenantProvisioningJob[] jobs)
            => CreateAsync(siteState, suspendedByBilling: false, jobs);

        public static async Task<Host> CreateAsync(TenantState siteState, bool suspendedByBilling, params TenantProvisioningJob[] jobs)
        {
            var settingsManager = new InMemoryShellSettingsManager();
            var shells = new ShellHost(settingsManager, Mock.Of<IShellContextFactory>(), new RunningShellTable(), Mock.Of<IExtensionManager>(), NullLogger<ShellHost>.Instance);

            var site = new ShellSettings { Name = "Shop1", RequestUrlHost = "shop1.example.net" };
            site.State = siteState;

            if (suspendedByBilling)
            {
                site[SubscriptionConstants.SuspendedBySubscriptionSetting] = "true";
            }
            await shells.UpdateShellSettingsAsync(site);

            var applier = new TenantSubscriptionEntitlementApplier(
                shells,
                settingsManager,
                new ShellSettings { Name = ShellSettings.DefaultShellName },
                new InMemoryTenantProvisioningJobStore(jobs),
                NullLogger<TenantSubscriptionEntitlementApplier>.Instance);

            return new Host { Shells = shells, Applier = applier };
        }
    }
}
