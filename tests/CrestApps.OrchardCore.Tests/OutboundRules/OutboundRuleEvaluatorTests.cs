using System.Reflection;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;
using static CrestApps.OrchardCore.Tests.OutboundRules.OutboundRulesKit;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// How what the rules say becomes one decision.
/// </summary>
public sealed class OutboundRuleEvaluatorTests
{
    private static readonly DateTime _nowUtc = new(2026, 11, 10, 17, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void WithoutARule_EverythingIsRefused()
    {
        // Act
        var decision = new OutboundRuleEvaluator([]).Evaluate(OutboundRuleSet.Empty, Selling(), OutboundFacts.Empty, _nowUtc);

        // Assert
        Assert.Equal(OutboundOutcome.Refused, decision.Outcome);
        Assert.Equal(OutboundReasonCodes.NoRules, decision.ReasonCode);
    }

    [Fact]
    public void ARefusal_BeatsANotYet_WhichBeatsAPermission()
    {
        // Arrange
        var wait = new FakeRule("wait", OutboundOutcome.NotBefore, _nowUtc.AddHours(1));
        var refuse = new FakeRule("refuse", OutboundOutcome.Refused);
        var allow = new FakeRule("allow", OutboundOutcome.Allowed);

        // Act
        var refused = Judge(allow, wait, refuse);
        var notYet = Judge(allow, wait);

        // Assert
        Assert.Equal(OutboundOutcome.Refused, refused.Outcome);
        Assert.Null(refused.NotBeforeUtc);
        Assert.Equal("refuse", refused.DecidingResult.RuleId);
        Assert.Equal(OutboundOutcome.NotBefore, notYet.Outcome);
        Assert.Equal(["allow", "refuse", "wait"], refused.Results.Select(result => result.RuleId));
    }

    [Fact]
    public void TheLaterOfTwoTimes_Wins()
    {
        // Act
        var decision = Judge(
            new FakeRule("a", OutboundOutcome.NotBefore, _nowUtc.AddHours(5)),
            new FakeRule("b", OutboundOutcome.NotBefore, _nowUtc.AddHours(1)));

        // Assert
        Assert.Equal(_nowUtc.AddHours(5), decision.NotBeforeUtc);
    }

    [Fact]
    public void ARuleThatFails_RefusesAndIsNamed()
    {
        // Act
        var decision = Judge(new FakeRule("allow", OutboundOutcome.Allowed), new FailingRule());

        // Assert
        Assert.Equal(OutboundOutcome.Refused, decision.Outcome);
        Assert.Equal(OutboundReasonCodes.GateUnavailable, decision.ReasonCode);
        Assert.Equal("failing", decision.DecidingResult.RuleId);
        Assert.Equal(nameof(InvalidTimeZoneException), decision.DecidingResult.Detail);
    }

    [Fact]
    public void AFamilyThatOnlyRecords_SaysWhatItWouldRefuse_AndRefusesNothing()
    {
        // Arrange
        var facts = Facts("US-FL").With(Site(site => site.RecordOnlyFamilies = [OutboundRuleFamilies.Hours, OutboundRuleFamilies.OptOut]));
        var night = Local("America/New_York", "2026-11-10T23:00:00");

        // Act
        var recorded = Evaluate(Selling(), facts, night);
        var asIfEnforced = Evaluator.Evaluate(RuleSet, Selling(), new OutboundFacts(facts), night, asIfEnforced: true);
        var stopped = Evaluate(Selling(), facts.With(OutboundFact.Known(OutboundFactKeys.OptOut, new OptOutFact
        {
            Stops = [new OptOutEntry { Channel = ConsentChannels.Phone, Source = "crm" }],
        })), night);

        // Assert
        Assert.Equal(OutboundOutcome.Allowed, recorded.Outcome);
        Assert.Contains(recorded.Results, result => result is { Outcome: OutboundOutcome.NotBefore, Enforced: false });
        Assert.Equal(OutboundOutcome.NotBefore, asIfEnforced.Outcome);
        Assert.Equal(OutboundReasonCodes.OptedOut, stopped.ReasonCode);
    }

    [Fact]
    public void AStoredFact_IsJudgedLikeTheOneThatWasCollected()
    {
        // Arrange
        var facts = Facts("US-FL", "US-TX").With(Agreed(new ConsentGrantFact { GrantId = "grant", Channel = ConsentChannels.Phone, Purposes = [ConsentPurposes.Marketing] }));
        var stored = System.Text.Json.JsonSerializer.Deserialize<OutboundFact[]>(System.Text.Json.JsonSerializer.Serialize(facts));
        var request = Selling(OutboundTechnology.AutomatedDialing);

        // Act
        var first = Evaluate(request, facts, _nowUtc);
        var again = Evaluate(request, stored, _nowUtc);

        // Assert
        Assert.Equal(
            first.Results.Select(result => (result.RuleId, result.Outcome, result.ReasonCode, result.NotBeforeUtc)),
            again.Results.Select(result => (result.RuleId, result.Outcome, result.ReasonCode, result.NotBeforeUtc)));
    }

    [Fact]
    public void TheEvaluatorAndItsRules_ReachNoStoreClockOrNetwork()
    {
        // Arrange: a stored decision has to give the same answer when it is judged again.
        string[] forbidden = ["YesSql", "OrchardCore.Modules", "System.Net", "Microsoft.Extensions.Http", "System.TimeProvider", "Microsoft.Extensions.DependencyInjection"];
        var types = typeof(OutboundRuleEvaluator).Assembly.GetTypes()
            .Where(type => type == typeof(OutboundRuleEvaluator) || typeof(IOutboundRule).IsAssignableFrom(type))
            .ToArray();

        // Act
        var found = types
            .SelectMany(type => type
                .GetMembers(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .SelectMany(GetTypes)
                .Where(used => forbidden.Any(name => used.FullName?.StartsWith(name, StringComparison.Ordinal) == true))
                .Select(used => $"{type.Name} uses {used.FullName}"))
            .ToArray();

        // Assert
        Assert.True(types.Length > 10);
        Assert.Empty(found);
        Assert.All(types.Where(type => type != typeof(OutboundRuleEvaluator)), type => Assert.NotNull(type.GetConstructor(Type.EmptyTypes)));
    }

    private static IEnumerable<Type> GetTypes(MemberInfo member)
        => member switch
        {
            FieldInfo field => [field.FieldType],
            MethodInfo method => [method.ReturnType, .. method.GetParameters().Select(parameter => parameter.ParameterType), .. GetLocals(method)],
            ConstructorInfo constructor => [.. constructor.GetParameters().Select(parameter => parameter.ParameterType), .. GetLocals(constructor)],
            _ => [],
        };

    private static IEnumerable<Type> GetLocals(MethodBase method)
        => method.GetMethodBody()?.LocalVariables.Select(local => local.LocalType) ?? [];

    private static OutboundDecision Judge(params IOutboundRule[] rules)
        => new OutboundRuleEvaluator(rules).Evaluate(OutboundRuleSet.Empty, Selling(), OutboundFacts.Empty, _nowUtc);

    private sealed class FakeRule(string name, OutboundOutcome outcome, DateTime? notBeforeUtc = null) : IOutboundRule
    {
        public string Name => name;

        public string Family => OutboundRuleFamilies.Hours;

        public IReadOnlyCollection<string> FactKeys => [];

        public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
            => [this.Pass() with { Outcome = outcome, NotBeforeUtc = notBeforeUtc, ReasonCode = name }];
    }

    private sealed class FailingRule : IOutboundRule
    {
        public string Name => "failing";

        public string Family => OutboundRuleFamilies.Hours;

        public IReadOnlyCollection<string> FactKeys => [];

        public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
            => throw new InvalidTimeZoneException();
    }
}
