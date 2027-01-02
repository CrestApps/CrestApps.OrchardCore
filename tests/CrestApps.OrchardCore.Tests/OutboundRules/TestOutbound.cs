using System.Collections.Concurrent;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Core.Texts;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Modules;
using OrchardCore.Settings;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// The real gate over a store in memory, for the tests of what comes before and after it. Without a rule of its own it
/// allows every contact; permits are only made by the gate, in tests as in the product.
/// </summary>
internal sealed class TestOutbound
{
    private const string SourceKey = "test";
    private const string TextSourceKey = "test-text";

    public static readonly DateTime NowUtc = new(2026, 11, 10, 17, 0, 0, DateTimeKind.Utc);

    private readonly MemoryStore _store = new();

    public TestOutbound(params IOutboundRule[] rules)
        : this(rules, facts: [])
    {
    }

    public TestOutbound(
        IReadOnlyCollection<IOutboundRule> rules,
        IReadOnlyCollection<IOutboundFactSource> facts,
        IReadOnlyCollection<IOutboundRefusalObserver> refusalObservers = null,
        DateTime? nowUtc = null)
    {
        UtcNow = nowUtc ?? NowUtc;
        var movingClock = new Mock<IClock>();
        movingClock.SetupGet(item => item.UtcNow).Returns(() => UtcNow);
        var clock = movingClock.Object;
        var siteSettings = new SiteSettings { SiteName = "Acme" };
        var siteService = Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(siteSettings));

        Gate = new DefaultOutboundRulesGate(
            new EmbeddedOutboundRuleSetProvider(),
            new OutboundRuleEvaluator([new AllowingRule(), .. rules]),
            new OutboundFactCollector(facts, NullLogger<OutboundFactCollector>.Instance),
            new OutboundRulesSettingsReader(siteService),
            _store,
            refusalObservers ?? [],
            new LocalLock(NullLogger<LocalLock>.Instance),
            clock,
            TimeProvider.System,
            Options.Create(CreateSources()),
            Options.Create(new OutboundRulesOptions()),
            NullLogger<DefaultOutboundRulesGate>.Instance);

        Guard = new OutboundLegGuard(_store, clock, NullLogger<OutboundLegGuard>.Instance);
        Reporter = new OutboundAttemptReporter(_store, clock, NullLogger<OutboundAttemptReporter>.Instance);
        Legs = new OutboundLegs(new Lazy<IOutboundRulesGate>(Gate), Guard, Reporter, NullLogger<OutboundLegs>.Instance);
        Transfers = new OutboundTransfers(Gate, Describer);
        Texts = new OutboundTexts(Gate, Reporter, Reporter, Describer, new DefaultPhoneNumberService(), siteService, new PassThroughStringLocalizer<OutboundTexts>());
    }

    /// <summary>
    /// Gets one that allows everything, for tests that only need a contact to be allowed.
    /// </summary>
    public static TestOutbound Allowing { get; } = new();

    /// <summary>
    /// Gets or sets the time.
    /// </summary>
    public DateTime UtcNow { get; set; }

    public IOutboundRulesGate Gate { get; }

    public IOutboundLegGuard Guard { get; }

    public OutboundAttemptReporter Reporter { get; }

    public OutboundLegs Legs { get; }

    public OutboundTransfers Transfers { get; }

    public OutboundTexts Texts { get; }

    public IOutboundDecisionDescriber Describer { get; } = new CodeDescriber();

    public IReadOnlyCollection<OutboundDecisionRecord> Records => [.. _store.Records.Values];

    /// <summary>
    /// Creates a gate that refuses every contact with a reason.
    /// </summary>
    /// <param name="reasonCode">The reason.</param>
    public static TestOutbound Refusing(string reasonCode)
        => new(new RefusingRule(reasonCode));

    /// <summary>
    /// Creates a gate that lets every contact wait until a time.
    /// </summary>
    /// <param name="notBeforeUtc">The time.</param>
    public static TestOutbound Waiting(DateTime notBeforeUtc)
        => new(new WaitingRule(notBeforeUtc));

    /// <summary>
    /// Creates a gate that allows every contact and asks something of it.
    /// </summary>
    /// <param name="kinds">What it asks.</param>
    public static TestOutbound Asking(params string[] kinds)
        => new(new AskingRule(kinds));

    /// <summary>
    /// Puts the gate in front of an SMS provider, as the product does with every one.
    /// </summary>
    /// <param name="provider">The provider, which may be missing.</param>
    public ISmsProvider Guarded(ISmsProvider provider)
        => provider is null ? null : new GuardedSmsProvider(provider, Guard, Texts, NullLogger<GuardedSmsProvider>.Instance);

    /// <summary>
    /// Asks the gate for a text and returns its permit.
    /// </summary>
    /// <param name="message">The text.</param>
    public async Task<OutboundPermit> PermitAsync(SmsMessage message)
        => (await Texts.AuthorizeAsync(
            new OutboundContactRequest
            {
                SourceKey = TextSourceKey,
                AttemptKey = Guid.NewGuid().ToString("N"),
            },
            message)).Permit;

    /// <summary>
    /// Asks the gate for a call to a number and returns its leg.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <param name="callerId">The number to show.</param>
    /// <param name="role">What the leg is for.</param>
    /// <param name="attemptKey">The attempt, or nothing for a new one.</param>
    public static OutboundLeg LegTo(
        string number,
        string callerId = null,
        string role = OutboundLegRoles.Destination,
        string attemptKey = null)
        => Allowing.CreateLeg(number, callerId, role, attemptKey);

    /// <summary>
    /// Decides about a contact that is made later, and returns the key of the attempt.
    /// </summary>
    public static string Attempt(string number, string callerId = null)
    {
        var key = Guid.NewGuid().ToString("N");

        var decision = Allowing.Gate.DecideAsync(new OutboundContactRequest
        {
            SourceKey = SourceKey,
            Destination = PhoneNumber.FromE164(number),
            CallerId = PhoneNumber.TryFromE164(callerId, out var shown) ? shown : default,
            AttemptKey = key,
        }).GetAwaiter().GetResult();

        Assert.True(decision.IsAllowed);

        return key;
    }

    public OutboundLeg CreateLeg(
        string number,
        string callerId = null,
        string role = OutboundLegRoles.Destination,
        string attemptKey = null)
    {
        // Everything is in memory, so the gate answers at once.
        var confirmation = Gate.AuthorizeAsync(new OutboundContactRequest
        {
            SourceKey = SourceKey,
            Destination = PhoneNumber.FromE164(number),
            CallerId = PhoneNumber.TryFromE164(callerId, out var shown) ? shown : default,
            AttemptKey = attemptKey ?? Guid.NewGuid().ToString("N"),
        }, new OutboundConfirmOptions
        {
            LegRole = role,
        }).GetAwaiter().GetResult();

        return confirmation.ToLeg(role);
    }

    private static OutboundSourceOptions CreateSources()
    {
        var services = new ServiceCollection();

        services
            .AddOptions()
            .AddTelephonyOutboundRules()
            .AddContactCenterTransferRules()
            .AddContactCenterDialerRules()
            .AddOmnichannelOutboundRules()
            .AddMessagingOutboundRules()
            .AddOutboundSmsGuard()
            .AddOutboundSource(TextSourceKey, source => source.Channel = ConsentChannels.Sms)
            .AddOutboundSource(SourceKey, source => source.Technology = OutboundTechnology.HumanDialed);

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<OutboundSourceOptions>>().Value;
    }

    private sealed class CodeDescriber : IOutboundDecisionDescriber
    {
        public Task<string> DescribeAsync(OutboundDecision decision, CancellationToken cancellationToken = default)
            => Task.FromResult(decision.IsAllowed ? null : decision.ReasonCode);

        public string DescribeReason(string reasonCode)
            => reasonCode;
    }

    private sealed class AllowingRule : IOutboundRule
    {
        public string Name => "allowing";

        public string Family => OutboundRuleFamilies.Destination;

        public IReadOnlyCollection<string> FactKeys => [];

        public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
            => [this.Pass()];
    }

    private sealed class RefusingRule(string reasonCode) : IOutboundRule
    {
        public string Name => "refusing";

        public string Family => OutboundRuleFamilies.Destination;

        public IReadOnlyCollection<string> FactKeys => [];

        public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
            => [this.Refuse(reasonCode)];
    }

    private sealed class AskingRule(string[] kinds) : IOutboundRule
    {
        public string Name => "asking";

        public string Family => OutboundRuleFamilies.Destination;

        public IReadOnlyCollection<string> FactKeys => [];

        public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
            => [this.Pass() with { Obligations = [.. kinds.Select(kind => new OutboundObligation(kind, null, Name))] }];
    }

    private sealed class WaitingRule(DateTime notBeforeUtc) : IOutboundRule
    {
        public string Name => "waiting";

        public string Family => OutboundRuleFamilies.Destination;

        public IReadOnlyCollection<string> FactKeys => [];

        public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
            => [this.Wait(notBeforeUtc, OutboundReasonCodes.OutsideHours)];
    }

    private sealed class MemoryStore : IOutboundDecisionStore
    {
        public Task<OutboundDecisionPage> PageAsync(OutboundDecisionQuery query, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        private readonly Lock _lock = new();

        public ConcurrentDictionary<string, OutboundDecisionRecord> Records { get; } = new(StringComparer.Ordinal);

        public Task<OutboundDecisionRecord> FindAsync(string attemptKey, CancellationToken cancellationToken = default)
            => Task.FromResult(Records.GetValueOrDefault(attemptKey));

        public Task<OutboundDecisionRecord> FindByIdAsync(string decisionId, CancellationToken cancellationToken = default)
            => Task.FromResult(Records.Values.FirstOrDefault(record => record.ItemId == decisionId));

        public Task<OutboundDecisionRecord> SaveAsync(
            string attemptKey,
            Func<OutboundDecisionRecord> create,
            Func<OutboundDecisionRecord, bool> change,
            CancellationToken cancellationToken = default)
        {
            lock (_lock)
            {
                if (!Records.TryGetValue(attemptKey, out var record))
                {
                    if (create is null)
                    {
                        return Task.FromResult<OutboundDecisionRecord>(null);
                    }

                    record = create();
                    Records[attemptKey] = record;
                }

                change(record);

                return Task.FromResult(record);
            }
        }

        public Task<IReadOnlyList<AttemptFact>> ListAttemptsAsync(
            IReadOnlyCollection<string> destinations,
            string party,
            DateTime sinceUtc,
            DateTime nowUtc,
            string exceptAttemptKey,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<AttemptFact>>([]);
    }
}
