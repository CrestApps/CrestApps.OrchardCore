using CrestApps.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Indexes;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Migrations;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Extensions;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Models;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// An earlier version disabled the site of a subscription that stopped being current without recording that billing did it.
/// Billing now switches a site back on only with that record, so after the upgrade those sites stayed off when the customer
/// paid. The upgrade adds the record, against Orchard Core's real <see cref="ShellHost"/> and a real database.
/// </summary>
public sealed class SuspendedSitesUpgradeStepTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-suspended-sites-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new TenantProvisioningJobIndexProvider()], SubscriptionConstants.TenantProvisioningCollectionName);
        await _store.InitializeAsync(TestContext.Current.CancellationToken);
        await _store.InitializeCollectionAsync(SubscriptionConstants.TenantProvisioningCollectionName, TestContext.Current.CancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await new TenantProvisioningJobMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ASiteBillingDisabledBeforeTheUpgrade_RunsAgainOnceItsSubscriptionIsPaid()
    {
        // Arrange
        var subscription = CreateSubscription(SubscriptionStatus.Expired);
        var shells = await CreateSiteAsync(TenantState.Disabled);
        await SaveJobsAsync(CreateJob("job-1", "sub-1", _now));

        // Act
        await UpgradeAsync(shells, subscription);
        await PayAsync(shells, subscription);

        // Assert
        Assert.True(shells.TryGetSettings("Shop1", out var site));
        Assert.Equal(TenantState.Running, site.State);
    }

    /// <summary>
    /// The site's settings are saved at once and its job with the batch, so a run that failed after marking a site left it
    /// half marked: the next run skipped it, and it stayed off after the customer paid.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASiteMarkedByARunThatFailed_RunsAgainOnceItsSubscriptionIsPaid(bool onlyTheSettingsWereSaved)
    {
        // Arrange
        var subscription = CreateSubscription(SubscriptionStatus.Expired);
        var shells = await CreateSiteAsync(TenantState.Disabled);
        await SaveJobsAsync(CreateJob("job-1", "sub-1", _now));

        if (onlyTheSettingsWereSaved)
        {
            Assert.True(shells.TryGetSettings("Shop1", out var settings));
            settings[SubscriptionConstants.SuspendedBySubscriptionSetting] = "true";
            await shells.UpdateShellSettingsAsync(settings);
            await UpgradeAsync(shells, subscription);
        }
        else
        {
            await UpgradeAsync(shells, subscription, fails: true);
        }

        // Act
        await PayAsync(shells, subscription);

        // Assert
        Assert.True(shells.TryGetSettings("Shop1", out var site));
        Assert.Equal(TenantState.Running, site.State);
    }

    /// <summary>
    /// Each site is committed as it is marked, which detaches the batch's jobs, so the next ones are saved as themselves
    /// rather than as copies.
    /// </summary>
    [Fact]
    public async Task SeveralSites_AreEachMarkedOnTheirOwnJob()
    {
        // Arrange
        var shells = await CreateSiteAsync(TenantState.Disabled);
        await shells.UpdateShellSettingsAsync(new ShellSettings { Name = "Shop2", RequestUrlHost = "shop2.example.net" }.AsDisabled());
        var second = CreateJob("job-2", "sub-1", _now.AddMinutes(1));
        second.TenantName = "Shop2";
        await SaveJobsAsync(CreateJob("job-1", "sub-1", _now), second);

        // Act
        await UpgradeAsync(shells, CreateSubscription(SubscriptionStatus.Expired));

        // Assert
        await using var session = _store.CreateSession();
        var jobs = (await session.Query<TenantProvisioningJob>(SubscriptionConstants.TenantProvisioningCollectionName).ListAsync(TestContext.Current.CancellationToken)).ToArray();
        Assert.Equal(2, jobs.Length);
        Assert.All(jobs, job =>
        {
            Assert.True(shells.TryGetSettings(job.TenantName, out var site));
            Assert.Equal(site.VersionId, job.SuspendedTenantVersionId);
        });
    }

    /// <summary>
    /// A disabled site whose subscription is current was disabled by a person, and paying doesn't undo that.
    /// </summary>
    [Fact]
    public async Task ASiteAPersonDisabled_StaysDisabled()
    {
        // Arrange
        var subscription = CreateSubscription(SubscriptionStatus.Active);
        var shells = await CreateSiteAsync(TenantState.Disabled);
        await SaveJobsAsync(CreateJob("job-1", "sub-1", _now));

        // Act
        await UpgradeAsync(shells, subscription);
        await PayAsync(shells, subscription);

        // Assert
        Assert.True(shells.TryGetSettings("Shop1", out var site));
        Assert.Equal(TenantState.Disabled, site.State);
    }

    /// <summary>
    /// A running site, and one whose name was sold again to somebody else, are left as they are.
    /// </summary>
    [Theory]
    [InlineData(TenantState.Running, false)]
    [InlineData(TenantState.Disabled, true)]
    public async Task OtherSites_AreNotMarked(TenantState state, bool soldAgain)
    {
        // Arrange
        var shells = await CreateSiteAsync(state);
        await SaveJobsAsync(soldAgain
            ? [CreateJob("job-1", "sub-1", _now.AddYears(-1)), CreateJob("job-2", "sub-2", _now)]
            : [CreateJob("job-1", "sub-1", _now)]);

        // Act
        await UpgradeAsync(shells, CreateSubscription(SubscriptionStatus.Expired));

        // Assert
        Assert.True(shells.TryGetSettings("Shop1", out var site));
        Assert.Equal(state, site.State);
        Assert.Null(site[SubscriptionConstants.SuspendedBySubscriptionSetting]);
    }

    private static Subscription CreateSubscription(SubscriptionStatus status)
        => new() { ItemId = "sub-1", Status = status, CurrentPeriodEndUtc = _now.AddDays(-1) };

    // A job as the earlier version recorded it.
    private static TenantProvisioningJob CreateJob(string id, string subscriptionId, DateTime createdUtc)
        => new() { ItemId = id, TenantName = "Shop1", SubscriptionId = subscriptionId, Status = TenantProvisioningStatus.Succeeded, CreatedUtc = createdUtc };

    private static async Task<ShellHost> CreateSiteAsync(TenantState state)
    {
        var shells = new ShellHost(new InMemoryShellSettingsManager(), Mock.Of<IShellContextFactory>(), new RunningShellTable(), Mock.Of<IExtensionManager>(), NullLogger<ShellHost>.Instance);
        var site = new ShellSettings { Name = "Shop1", RequestUrlHost = "shop1.example.net" };
        site.State = state;
        await shells.UpdateShellSettingsAsync(site);

        return shells;
    }

    private async Task SaveJobsAsync(params TenantProvisioningJob[] jobs)
    {
        await using var session = _store.CreateSession();
        var store = new TenantProvisioningJobStore(session, new TestClock(_now));

        foreach (var job in jobs)
        {
            await store.CreateAsync(job, TestContext.Current.CancellationToken);
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task UpgradeAsync(ShellHost shells, Subscription subscription, bool fails = false)
    {
        await using var session = _store.CreateSession();
        var clock = new TestClock(_now);
        var jobs = new TenantProvisioningJobStore(session, clock);
        var subscriptions = new SubscriptionManager(new InMemorySubscriptionStore(subscription), [], NullLogger<CatalogManager<Subscription>>.Instance);
        var step = new SuspendedSitesUpgradeStep(
            session,
            jobs,
            new TenantProvisioningFollowUp(subscriptions, jobs, shells, clock, [], [], NullLogger<TenantProvisioningFollowUp>.Instance),
            shells,
            new ShellSettings { Name = ShellSettings.DefaultShellName },
            clock,
            NullLogger<SuspendedSitesUpgradeStep>.Instance);

        Assert.True(await step.RunAsync(new ResumableStepContext(), TestContext.Current.CancellationToken));

        // A run that fails after this site has its scope's session canceled.
        if (fails)
        {
            await session.CancelAsync();

            return;
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    // The customer pays, and the entitlement the earlier version recorded, with only the site's name, is applied.
    private async Task PayAsync(ShellHost shells, Subscription subscription)
    {
        subscription.Status = SubscriptionStatus.Active;

        await using var session = _store.CreateSession();
        var applier = new TenantSubscriptionEntitlementApplier(
            shells,
            new ShellSettings { Name = ShellSettings.DefaultShellName },
            new TenantProvisioningJobStore(session, new TestClock(_now)),
            NullLogger<TenantSubscriptionEntitlementApplier>.Instance);

        await applier.ApplyAsync(new SubscriptionEntitlementContext(
            subscription,
            new SubscriptionEntitlement { Kind = SubscriptionConstants.EntitlementKinds.Tenant, Value = "Shop1" }));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
