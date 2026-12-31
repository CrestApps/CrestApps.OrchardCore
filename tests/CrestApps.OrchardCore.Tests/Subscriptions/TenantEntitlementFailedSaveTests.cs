using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Indexes;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Migrations;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Extensions;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Models;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// Issue 1797: disabling a sold site changes the tenant at once, while everything else the request changed is saved when it
/// ends. When that save failed, the site stayed disabled for good, also after its customer paid. These tests use Orchard
/// Core's real <see cref="ShellHost"/> and a real database session, which is left without a commit where the save fails.
/// </summary>
public sealed class TenantEntitlementFailedSaveTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-suspension-{Guid.NewGuid():N}.db");
    private readonly InMemoryShellSettingsManager _settingsManager = new();
    private readonly ShellHost _shells;
    private IStore _store;

    public TenantEntitlementFailedSaveTests()
        => _shells = new ShellHost(_settingsManager, Mock.Of<IShellContextFactory>(), new RunningShellTable(), Mock.Of<IExtensionManager>(), NullLogger<ShellHost>.Instance);

    public async ValueTask InitializeAsync()
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new TenantProvisioningJobIndexProvider()], SubscriptionConstants.TenantProvisioningCollectionName);
        await _store.InitializeAsync(TestContext.Current.CancellationToken);
        await _store.InitializeCollectionAsync(SubscriptionConstants.TenantProvisioningCollectionName, TestContext.Current.CancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
            await new TenantProvisioningJobMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            await CreateStore(session).CreateAsync(new TenantProvisioningJob { ItemId = "job-1", TenantName = "Shop1", SubscriptionId = "sub-1", Status = TenantProvisioningStatus.Succeeded, CreatedUtc = _now }, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await _shells.UpdateShellSettingsAsync(new ShellSettings { Name = "Shop1", RequestUrlHost = "shop1.example.net" }.AsRunning());
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ApplyAsync_WhenBillingsDisableWasNotSavedAndWasRetried_RunsTheSiteAgain()
    {
        // Arrange
        await RevokeAsync(saved: false);
        await RevokeAsync();

        Assert.Equal(TenantState.Disabled, GetSite().State);

        // Act
        await ApplyAsync();

        // Assert
        Assert.Equal(TenantState.Running, GetSite().State);
    }

    /// <summary>
    /// The customer pays before billing tries again.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_WhenBillingsDisableWasNotSavedAndNothingRetriedIt_RunsTheSiteAgain()
    {
        // Arrange
        await RevokeAsync(saved: false);

        // Act
        await ApplyAsync();

        // Assert
        Assert.Equal(TenantState.Running, GetSite().State);
    }

    /// <summary>
    /// The subscription's transition goes on when an entitlement fails, so the request can be saved although the disable
    /// failed after the tenant was changed.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_WhenBillingsDisableFailedAfterItChangedTheTenant_RunsTheSiteAgain()
    {
        // Arrange
        _shells.ReloadingAsync += FailToReload;
        await Assert.ThrowsAsync<InvalidOperationException>(() => RevokeAsync());
        _shells.ReloadingAsync -= FailToReload;

        Assert.Equal(TenantState.Disabled, GetSite().State);

        // Act
        await ApplyAsync();

        // Assert
        Assert.Equal(TenantState.Running, GetSite().State);

        static Task FailToReload(string tenant)
            => throw new InvalidOperationException("The tenant can't be reloaded.");
    }

    /// <summary>
    /// An operator who disables the site keeps it disabled, whatever the subscriber pays, also when billing disabled it
    /// first and failed to save that: the retry must not take the operator's change for billing's.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApplyAsync_WhenTheOperatorEnabledAndDisabledTheSiteAfterTheFailedSave_StaysDisabled(bool retried)
    {
        // Arrange
        await RevokeAsync(saved: false);
        await ChangeByHandAsync(site => site.AsRunning());
        await ChangeByHandAsync(site => site.AsDisabled());

        if (retried)
        {
            await RevokeAsync();
        }

        // Act
        await ApplyAsync();

        // Assert
        Assert.Equal(TenantState.Disabled, GetSite().State);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApplyAsync_WhenTheOperatorChangedTheDisabledSiteAfterTheFailedSave_StaysDisabled(bool retried)
    {
        // Arrange
        await RevokeAsync(saved: false);
        await ChangeByHandAsync(site => site.RequestUrlHost = "another.example.net");

        if (retried)
        {
            await RevokeAsync();
        }

        // Act
        await ApplyAsync();

        // Assert
        Assert.Equal(TenantState.Disabled, GetSite().State);
    }

    /// <summary>
    /// Billing finds the site an operator disabled already disabled, and doesn't make it its own.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_WhenTheOperatorDisabledTheSiteBeforeBillingDid_StaysDisabled()
    {
        // Arrange
        await ChangeByHandAsync(site => site.AsDisabled());
        await RevokeAsync();

        // Act
        await ApplyAsync();

        // Assert
        Assert.Equal(TenantState.Disabled, GetSite().State);
    }

    private Task RevokeAsync(bool saved = true)
        => InRequestAsync(applier => applier.RevokeAsync(Context(SubscriptionStatus.Expired)), saved);

    private Task ApplyAsync()
        => InRequestAsync(applier => applier.ApplyAsync(Context(SubscriptionStatus.Active)), saved: true);

    // Every request has a session of its own, saved when it ends. Without the commit the database keeps nothing of it.
    private async Task InRequestAsync(Func<TenantSubscriptionEntitlementApplier, Task> request, bool saved)
    {
        await using var session = _store.CreateSession();

        await request(new TenantSubscriptionEntitlementApplier(
            _shells,
            _settingsManager,
            new ShellSettings { Name = ShellSettings.DefaultShellName },
            CreateStore(session),
            NullLogger<TenantSubscriptionEntitlementApplier>.Instance));

        if (saved)
        {
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        else
        {
            await session.CancelAsync();
        }
    }

    // What the Tenants page does.
    private async Task ChangeByHandAsync(Action<ShellSettings> change)
    {
        var site = GetSite();
        change(site);

        await _shells.UpdateShellSettingsAsync(site);
    }

    private ShellSettings GetSite()
    {
        Assert.True(_shells.TryGetSettings("Shop1", out var site));

        return site;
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

    private static TenantProvisioningJobStore CreateStore(ISession session)
        => new(session, Mock.Of<IClock>(clock => clock.UtcNow == _now));
}
