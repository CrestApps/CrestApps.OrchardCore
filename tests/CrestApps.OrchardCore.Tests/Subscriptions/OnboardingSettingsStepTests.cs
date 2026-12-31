using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Indexes;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Migrations;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using Moq;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// Issue #1802: a store's onboarding settings were kept in two deferred tasks, which a restart lost for good, and with
/// them the sites the store could sell. The work is a resumable step now, asked for by the versions that turned the
/// settings off and never again.
/// </summary>
public sealed class OnboardingSettingsStepTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Dictionary<string, string> _fromVersion1 = new() { [OnboardingSettingsStep.BuyerChoices] = bool.TrueString };

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-onboarding-step-{Guid.NewGuid():N}.db");
    private readonly RecordingLogger<OnboardingSettingsStep> _log = new();
    private readonly RecordingLogger<TenantOnboardingMigrations> _migrationLog = new();
    private readonly SiteSettings _site = new() { IsReadOnly = false };
    private readonly Mock<ISiteService> _siteService = new();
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

        _siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(_site);
        _siteService.Setup(service => service.LoadSiteSettingsAsync()).ReturnsAsync(_site);
        _siteService.Setup(service => service.UpdateSiteSettingsAsync(It.IsAny<ISite>())).Returns(Task.CompletedTask);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// The first run is part of the tenant's activation. It reads every site, so the store answers its first request with the
    /// settings it had, however many sites it sold.
    /// </summary>
    [Fact]
    public async Task OneRun_ReadsEverySite_AndDecides()
    {
        // Arrange
        await SaveAsync([.. Enumerable.Range(1, 1200).Select(number => Site(number, prefix: null, domain: $"shop{number}.example.net")), Site(9999, prefix: "my-own")]);
        await using var session = _store.CreateSession();

        // Act
        var passes = await ResumableStepKit.RunToEndAsync(new OnboardingSettingsStep(session, _siteService.Object, _log), _fromVersion1);

        // Assert
        Assert.Equal(1, passes);
        Assert.True(Settings.AllowCustomPrefix);
        Assert.True(Settings.AllowPrefixOnStoreHost);
    }

    /// <summary>
    /// The sites read already are not read again after a restart: what the first pass learned from the only one on a prefix of
    /// the store's address is kept, although that site can't be read any more by the next pass.
    /// </summary>
    [Fact]
    public async Task ARunStoppedPartWay_GoesOnFromItsCursor()
    {
        // Arrange
        await SaveAsync(Site(1, prefix: "shop1"), Site(2, prefix: null, domain: "shop2.example.net"), Site(3, prefix: null, domain: "shop3.example.net"));
        await using var session = _store.CreateSession();
        var document = Pending();

        // Act
        var pending = await ResumableStepKit.PassAsync(document, Step(session));
        var cursor = document.Pending[OnboardingSettingsStep.StepName].Cursor;
        await ResumableStepKit.CorruptAsync<TenantProvisioningJobIndex>(_store, SubscriptionConstants.TenantProvisioningCollectionName, "job-2");
        await ResumableStepKit.CorruptAsync<TenantProvisioningJobIndex>(_store, SubscriptionConstants.TenantProvisioningCollectionName, "job-1");
        var pendingAfterSecond = await ResumableStepKit.PassAsync(document, Step(session));

        // Assert
        Assert.True(pending);
        Assert.Equal("job-2", cursor);
        Assert.False(pendingAfterSecond);
        Assert.True(Settings.AllowPrefixOnStoreHost);
        Assert.Empty(_log.At(LogLevel.Warning));
        _siteService.Verify(service => service.UpdateSiteSettingsAsync(It.IsAny<ISite>()), Times.Once);
    }

    /// <summary>
    /// Somebody who changes one of these settings while a stopped run is still pending has chosen, whatever they changed it
    /// with: nothing is turned on after that.
    /// </summary>
    [Theory]
    [InlineData("nothing", true)]
    [InlineData("custom prefix", false)]
    [InlineData("host names", false)]
    [InlineData("base domain", false)]
    [InlineData("another setting", true)]
    public async Task SettingsChangedWhileARunIsStopped_AreLeftAlone(string change, bool turnedOn)
    {
        // Arrange
        _site.Put(new SubscriptionOnboardingSettings { AllowCustomPrefix = true, ReservedHosts = ["operator.com"], AllowCustomDomains = true, BaseDomain = "sites.operator.com" });
        await SaveAsync(Site(1, prefix: "shop1"), Site(2, prefix: "shop2"), Site(3, prefix: "shop3"));
        await using var session = _store.CreateSession();
        var document = Pending();
        await ResumableStepKit.PassAsync(document, Step(session));

        var settings = Settings;

        switch (change)
        {
            case "custom prefix":
                settings.AllowCustomPrefix = false;
                break;
            case "host names":
                settings.ReservedHosts = [];
                break;
            case "base domain":
                settings.BaseDomain = null;
                break;
            case "another setting":
                settings.Schema = "saas";
                break;
        }

        _site.Put(settings);

        // Act
        var pending = await ResumableStepKit.PassAsync(document, Step(session));

        // Assert
        Assert.False(pending);
        Assert.Equal(turnedOn, Settings.AllowPrefixOnStoreHost);
    }

    /// <summary>
    /// A site that stops right after the last pass, before the step is taken off the pending ones, runs that pass again.
    /// By then the settings are the operator's.
    /// </summary>
    [Fact]
    public async Task ASettingAnOperatorTurnedOff_StaysOff_WhenTheRunIsRepeated()
    {
        // Arrange
        await SaveAsync(Site(1, prefix: "my-own"));
        await using var session = _store.CreateSession();
        await ResumableStepKit.RunToEndAsync(Step(session), _fromVersion1);
        var kept = (Settings.AllowCustomPrefix, Settings.AllowPrefixOnStoreHost);
        _site.Put(new SubscriptionOnboardingSettings());

        // Act
        await ResumableStepKit.RunToEndAsync(Step(session), _fromVersion1);

        // Assert
        Assert.Equal((true, true), kept);
        Assert.False(Settings.AllowCustomPrefix);
        Assert.False(Settings.AllowPrefixOnStoreHost);
    }

    /// <summary>
    /// A store from the first version gets both: what buyers could choose, over all its sites, before the prefix on the
    /// store's address, which looks at whether custom domains are on.
    /// </summary>
    [Fact]
    public async Task AStoreFromTheFirstVersion_KeepsWhatBuyersCouldChoose_ThenItsPrefixSites()
    {
        // Arrange: the site with a domain of its own, which turns custom domains on, comes last.
        _site.Put(new SubscriptionOnboardingSettings { BaseDomain = "sites.operator.com", ReservedHosts = ["operator.com"] });
        await SaveAsync(Site(1, prefix: "shop1"), Site(2, prefix: "my-own"), Site(3, prefix: null, domain: "shop3.example.net"));
        await using var session = _store.CreateSession();

        // Act
        await ResumableStepKit.RunToEndAsync(Step(session), _fromVersion1);

        // Assert
        Assert.True(Settings.AllowCustomDomains);
        Assert.True(Settings.AllowCustomPrefix);
        Assert.True(Settings.AllowPrefixOnStoreHost);
    }

    [Fact]
    public async Task ASecondFullRun_ChangesNothing()
    {
        // Arrange
        await SaveAsync(Site(1, prefix: "my-own"), Site(2, prefix: "shop2"), Site(3, prefix: "shop3"));
        await using var session = _store.CreateSession();
        await ResumableStepKit.RunToEndAsync(Step(session), _fromVersion1);
        var jobs = await ResumableStepKit.SnapshotAsync(_store, SubscriptionConstants.TenantProvisioningCollectionName);
        _siteService.Invocations.Clear();

        // Act
        await ResumableStepKit.RunToEndAsync(Step(session), _fromVersion1);

        // Assert
        Assert.True(Settings.AllowCustomPrefix);
        Assert.True(Settings.AllowPrefixOnStoreHost);
        _siteService.Verify(service => service.UpdateSiteSettingsAsync(It.IsAny<ISite>()), Times.Never);
        Assert.Equal(jobs, await ResumableStepKit.SnapshotAsync(_store, SubscriptionConstants.TenantProvisioningCollectionName));
    }

    [Fact]
    public async Task ASiteThatCannotBeRead_IsSkippedAndLogged()
    {
        // Arrange
        await SaveAsync(Site(1, prefix: "shop1"), Site(2, prefix: null, domain: "shop2.example.net"), Site(3, prefix: "shop3"));
        await ResumableStepKit.CorruptAsync<TenantProvisioningJobIndex>(_store, SubscriptionConstants.TenantProvisioningCollectionName, "job-1");
        await using var session = _store.CreateSession();

        // Act
        await ResumableStepKit.RunToEndAsync(Step(session));

        // Assert: the setting is kept because of the third site.
        Assert.True(Settings.AllowPrefixOnStoreHost);
        Assert.Contains("job-1", Assert.Single(_log.At(LogLevel.Warning)), StringComparison.Ordinal);
    }

    /// <summary>
    /// An operator may have turned the settings off since the upgrade, so no version asks for the step again: a store that
    /// is at version 3 has nothing left to run.
    /// </summary>
    [Fact]
    public async Task OnlyTheVersionsThatTurnedTheSettingsOff_AskForTheStep()
    {
        // Arrange
        var fromVersion1 = new ResumableStepsDocument();
        var fromVersion2 = new ResumableStepsDocument();

        // Act
        var second = await Migrations(fromVersion1).UpdateFrom1Async();
        var third = await Migrations(fromVersion2).UpdateFrom2Async();

        // Assert
        Assert.Equal(2, second);
        Assert.Equal(3, third);
        Assert.Contains(OnboardingSettingsStep.BuyerChoices, fromVersion1.Pending[OnboardingSettingsStep.StepName].Data);
        Assert.Equal([OnboardingSettingsStep.SettingsKey], fromVersion2.Pending[OnboardingSettingsStep.StepName].Data.Keys);
        Assert.Equal(["UpdateFrom1Async", "UpdateFrom2Async"], typeof(TenantOnboardingMigrations).GetMethods()
            .Select(method => method.Name)
            .Where(name => name.StartsWith("UpdateFrom", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal));
    }

    private static ResumableStepsDocument Pending()
        => new() { Pending = { [OnboardingSettingsStep.StepName] = new ResumableStepContext() } };

    /// <summary>
    /// The settings a store has when its upgrade begins are kept as the step is asked for, so they are known even when the
    /// first run fails before it keeps anything. A store from the first version asks twice; only the second starts a run.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SettingsChangedBeforeTheFirstRunThatWorks_AreLeftAlone(bool changed)
    {
        // Arrange
        await SaveAsync(Site(1, prefix: null, domain: "shop1.example.net"), Site(2, prefix: "my-own"));
        await using var session = _store.CreateSession();
        var document = new ResumableStepsDocument();
        var migrations = Migrations(document);
        await migrations.UpdateFrom1Async();
        await migrations.UpdateFrom2Async();

        if (changed)
        {
            _site.Put(new SubscriptionOnboardingSettings { ReservedHosts = ["operator.com"] });
        }

        // Act
        await ResumableStepKit.PassAsync(document, new OnboardingSettingsStep(session, _siteService.Object, _log));

        // Assert
        Assert.Empty(document.Pending);
        Assert.False(Settings.AllowCustomDomains);
        Assert.Equal(!changed, Settings.AllowCustomPrefix);
        Assert.Equal(!changed, Settings.AllowPrefixOnStoreHost);
    }

    /// <summary>
    /// The migrations of one start share a transaction, so settings that can't be read must not fail this one: the step is
    /// asked for all the same, and knows it.
    /// </summary>
    [Theory]
    [InlineData("null")]
    [InlineData("""{ "ReservedHosts": "operator.com" }""")]
    public async Task SettingsThatCannotBeRead_DoNotFailTheMigration(string stored)
    {
        // Arrange
        _site.Properties[nameof(SubscriptionOnboardingSettings)] = JsonNode.Parse(stored);
        var document = new ResumableStepsDocument();

        // Act
        var version = await Migrations(document).UpdateFrom2Async();

        // Assert
        Assert.Equal(3, version);
        Assert.Equal(OnboardingSettingsStep.Unreadable, document.Pending[OnboardingSettingsStep.StepName].Data[OnboardingSettingsStep.SettingsKey]);
        Assert.Single(_migrationLog.At(LogLevel.Warning));
    }

    /// <summary>
    /// Settings that can't be read as the upgrade begins are the operator's to repair, and what they repair them to stays.
    /// </summary>
    [Theory]
    [InlineData("null", false)]
    [InlineData("null", true)]
    [InlineData("""{ "ReservedHosts": "operator.com" }""", true)]
    public async Task SettingsRepairedAfterTheUpgradeBegan_AreLeftAlone(string stored, bool ranBefore)
    {
        // Arrange
        await SaveAsync(Site(1, prefix: "my-own"));
        await using var session = _store.CreateSession();
        _site.Properties[nameof(SubscriptionOnboardingSettings)] = JsonNode.Parse(stored);
        var document = new ResumableStepsDocument();
        var migrations = Migrations(document);
        await migrations.UpdateFrom1Async();
        await migrations.UpdateFrom2Async();

        if (ranBefore)
        {
            await ResumableStepKit.PassAsync(document, Step(session));
        }

        _site.Put(new SubscriptionOnboardingSettings { ReservedHosts = ["operator.com"] });

        // Act
        await ResumableStepKit.PassAsync(document, Step(session));

        // Assert
        Assert.Empty(document.Pending);
        Assert.False(Settings.AllowCustomPrefix);
        Assert.False(Settings.AllowPrefixOnStoreHost);
    }

    private SubscriptionOnboardingSettings Settings => _site.GetOrCreate<SubscriptionOnboardingSettings>();

    private TenantOnboardingMigrations Migrations(ResumableStepsDocument document)
        => new(Mock.Of<IContentDefinitionManager>(), CheckoutMigrationTestHelper.Steps(document), _siteService.Object, _migrationLog);

    private static TenantProvisioningJob Site(int number, string prefix, string domain = null)
        => new()
        {
            ItemId = $"job-{number}",
            TenantName = $"Shop{number}",
            Prefix = prefix,
            Domains = domain is null ? [] : [domain],
            Status = TenantProvisioningStatus.Succeeded,
            CreatedUtc = _now,
        };

    private OnboardingSettingsStep Step(global::YesSql.ISession session)
        => new(session, _siteService.Object, _log) { BatchSize = 2 };

    private async Task SaveAsync(params TenantProvisioningJob[] jobs)
    {
        await using var session = _store.CreateSession();
        var store = new TenantProvisioningJobStore(session, Mock.Of<IClock>(clock => clock.UtcNow == _now));

        foreach (var job in jobs)
        {
            await store.CreateAsync(job, TestContext.Current.CancellationToken);
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
