using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Facts;
using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Migrations;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.Tests.AgenticCommerce;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// The gate of one site on a real SQLite store. A node is one server of the site: each has its own services, and they
/// share the database and the lock.
/// </summary>
internal sealed class OutboundRulesSite : IOutboundRuleSetProvider, IAsyncDisposable
{
    public const string SourceKey = "test";

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"outbound-rules-{Guid.NewGuid():N}.db");
    private readonly IDistributedLock _lock = new LocalLock(NullLogger<LocalLock>.Instance);
    private SiteSettings _siteSettings = new();

    public IStore Store { get; private set; }

    public InMemoryDocumentManager<ResumableStepsDocument> PendingSteps { get; } = new();

    public DateTime NowUtc { get; set; } = new(2026, 11, 10, 17, 0, 0, DateTimeKind.Utc);

    public List<OutboundFact> Facts { get; set; } = OutboundRulesKit.Facts("US-FL");

    public OutboundSourceOptions Sources { get; } = new();

    public OutboundRuleEvaluator Evaluator { get; set; } = OutboundRulesKit.Evaluator;

    /// <summary>
    /// Gets or sets the rules. Other ones are what an update of the site brings.
    /// </summary>
    public OutboundRuleSet RuleSet { get; set; } = OutboundRulesKit.RuleSet;

    public bool IsStoreBroken { get; set; }

    public static async Task<OutboundRulesSite> CreateAsync(CancellationToken cancellationToken)
    {
        var site = new OutboundRulesSite();
        site.Sources.Add(SourceKey, source => source.Technology = OutboundTechnology.HumanDialed);
        site.Store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={site._databasePath};Pooling=False"));
        site.Store.RegisterIndexes([new OutboundDecisionIndexProvider(), new ReassignedNumberIndexProvider(), new OutboundPreviewIndexProvider(), new OutboundRuleSetIndexProvider(), new OutboundAuditIndexProvider()], OutboundRulesConstants.CollectionName);

        await site.Store.InitializeAsync(cancellationToken);
        await site.Store.InitializeCollectionAsync(OutboundRulesConstants.CollectionName, cancellationToken);

        await using var session = site.Store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);

        await new OutboundDecisionMigrations { SchemaBuilder = new SchemaBuilder(site.Store.Configuration, transaction) }.CreateAsync();
        await new ReassignedNumberMigrations { SchemaBuilder = new SchemaBuilder(site.Store.Configuration, transaction) }.CreateAsync();
        await new OutboundPreviewMigrations { SchemaBuilder = new SchemaBuilder(site.Store.Configuration, transaction) }.CreateAsync();
        await new OutboundRuleSetMigrations { SchemaBuilder = new SchemaBuilder(site.Store.Configuration, transaction) }.CreateAsync();
        await new OutboundAuditMigrations { SchemaBuilder = new SchemaBuilder(site.Store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(cancellationToken);

        return site;
    }

    public void Change(Action<OutboundRulesSettings> change)
    {
        // An entity gives the object it read first, so changed settings are another entity's.
        var settings = _siteSettings.GetOrCreate<OutboundRulesSettings>();
        change(settings);
        _siteSettings = new SiteSettings();
        _siteSettings.Put(settings);
    }

    public Node CreateNode()
        => new(this);

    /// <inheritdoc/>
    public OutboundRuleSet GetRuleSet()
        => RuleSet;

    public async Task<OutboundDecisionRecord[]> ListAsync(CancellationToken cancellationToken)
    {
        await using var session = Store.CreateSession();

        return [.. await session.Query<OutboundDecisionRecord, OutboundDecisionIndex>(collection: OutboundRulesConstants.CollectionName).ListAsync(cancellationToken)];
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(Store, _databasePath);

        return ValueTask.CompletedTask;
    }

    internal sealed class Node : IAsyncDisposable
    {
        private readonly OutboundRulesSite _site;
        private readonly IClock _clock;

        public Node(OutboundRulesSite site)
        {
            _site = site;
            Session = site.Store.CreateSession();

            var clock = new Mock<IClock>();
            clock.SetupGet(item => item.UtcNow).Returns(() => site.NowUtc);
            _clock = clock.Object;

            var siteService = new Mock<ISiteService>();
            siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(() => site._siteSettings);

            Settings = new OutboundRulesSettingsReader(siteService.Object);
            RuleSets = new OutboundRuleSetArchive(site.Store, site, clock.Object);
            Decisions = new OutboundDecisionStore(site.Store, Session, RuleSets, TimeProvider.System);

            IOutboundDecisionStore store = site.IsStoreBroken ? CreateBrokenStore() : Decisions;

            Gate = new DefaultOutboundRulesGate(
                site,
                site.Evaluator,
                new OutboundFactCollector([new FixedFactSource(site), new AttemptsFactSource(Decisions, [], Settings)], NullLogger<OutboundFactCollector>.Instance),
                Settings,
                store,
                [],
                site._lock,
                clock.Object,
                TimeProvider.System,
                Options.Create(site.Sources),
                Options.Create(new OutboundRulesOptions()),
                NullLogger<DefaultOutboundRulesGate>.Instance);
            Guard = new OutboundLegGuard(store, clock.Object, NullLogger<OutboundLegGuard>.Instance);
            Reporter = new OutboundAttemptReporter(store, clock.Object, NullLogger<OutboundAttemptReporter>.Instance);
        }

        public ISession Session { get; }

        public OutboundRulesSettingsReader Settings { get; }

        public OutboundDecisionStore Decisions { get; }

        /// <summary>
        /// Gets the rules of every version.
        /// </summary>
        public OutboundRuleSetArchive RuleSets { get; }

        /// <summary>
        /// Gets the checks of past decisions.
        /// </summary>
        public OutboundAudits Audits
            => new(_site, new ResumableSteps(_site.PendingSteps), _site.Store, _clock, new DefaultIdGenerator());

        public IOutboundRulesGate Gate { get; }

        public IOutboundLegGuard Guard { get; }

        public OutboundAttemptReporter Reporter { get; }

        public OutboundPreviews CreatePreviews(params IOutboundPreviewSource[] sources)
            => new(sources, new ResumableSteps(_site.PendingSteps), _site.Store, _clock, new DefaultIdGenerator());

        public ValueTask DisposeAsync()
            => Session.DisposeAsync();

        private static IOutboundDecisionStore CreateBrokenStore()
        {
            var store = new Mock<IOutboundDecisionStore>(MockBehavior.Strict);
            store.Setup(item => item.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("The disk is gone."));
            store
                .Setup(item => item.SaveAsync(It.IsAny<string>(), It.IsAny<Func<OutboundDecisionRecord>>(), It.IsAny<Func<OutboundDecisionRecord, bool>>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new IOException("The disk is gone."));

            return store.Object;
        }
    }

    private sealed class FixedFactSource(OutboundRulesSite site) : IOutboundFactSource
    {
        public IReadOnlyCollection<string> Keys => [.. site.Facts.Select(fact => fact.Key).Where(key => key != OutboundFactKeys.Attempts)];

        public Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyCollection<OutboundFact>>([.. site.Facts.Where(fact => fact.Key != OutboundFactKeys.Attempts)]);
    }
}
