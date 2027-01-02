using CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// How many of a campaign's answered calls may be abandoned before it dials more slowly.
/// </summary>
public sealed class AbandonmentRuleTests
{
    private static readonly DateTime _nowUtc = new(2026, 11, 10, 17, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("US-FL", 3, true)]
    [InlineData("US-FL", 4, false)]
    [InlineData("CA-ON", 5, true)]
    [InlineData("CA-ON", 6, false)]
    public void CampaignAboveTheLimitOfThePlace_WaitsForAnAgent(string place, int abandoned, bool isAllowed)
    {
        // Act
        var decision = Evaluate(place, new AbandonmentFact { Days = [Day(0, 100, abandoned)] });

        // Assert
        Assert.Equal(isAllowed, decision.IsAllowed);
        Assert.Equal(isAllowed ? OutboundReasonCodes.Passed : OutboundReasonCodes.AbandonmentTooHigh, decision.ReasonCode ?? OutboundReasonCodes.Passed);
    }

    // With an agent already held for the call nobody can be abandoned, so the campaign goes on, one call at a time.
    [Fact]
    public void CampaignAboveTheLimit_StillCallsForAnAgentWhoWaits()
    {
        // Act
        var decision = Evaluate("US-FL", new AbandonmentFact { Days = [Day(0, 100, 20)], AgentIsWaiting = true });

        // Assert
        Assert.True(decision.IsAllowed);
    }

    // The United States look at the last 30 days and Canada at the calendar month.
    [Theory]
    [InlineData("US-FL", 29, false)]
    [InlineData("US-FL", 30, true)]
    [InlineData("CA-ON", 9, false)]
    [InlineData("CA-ON", 10, true)]
    public void CallsOutsideTheWindow_DoNotCount(string place, int daysAgo, bool isAllowed)
    {
        // Act
        var decision = Evaluate(place, new AbandonmentFact { Days = [Day(daysAgo, 100, 50)] });

        // Assert
        Assert.Equal(isAllowed, decision.IsAllowed);
    }

    [Fact]
    public void CallsAreAddedUp_BeforeTheShareIsTaken()
    {
        // Act
        var decision = Evaluate("US-FL", new AbandonmentFact { Days = [Day(0, 10, 2), Day(1, 990, 10)] });

        // Assert
        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public void AnswersThatCannotBeCounted_HoldTheCallBack()
    {
        // Act
        var decision = Evaluate("US-FL", fact: null);

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Equal(OutboundReasonCodes.EvidenceUnavailable, decision.ReasonCode);
        Assert.NotNull(decision.NotBeforeUtc);
    }

    [Fact]
    public void CallDialedByAPerson_HasNoLimit()
    {
        // Act
        var decision = Evaluate("US-FL", new AbandonmentFact { Days = [Day(0, 100, 50)] }, OutboundTechnology.HumanDialed);

        // Assert
        Assert.True(decision.IsAllowed);
    }

    private static AbandonmentDay Day(int daysAgo, int answered, int abandoned)
        => new()
        {
            Day = DateOnly.FromDateTime(_nowUtc).AddDays(-daysAgo),
            Answered = answered,
            Abandoned = abandoned,
        };

    private static OutboundDecision Evaluate(string place, AbandonmentFact fact, OutboundTechnology technology = OutboundTechnology.AutomatedDialing)
    {
        var request = OutboundRulesKit.Selling(technology) with
        {
            DialerProfileId = "profile1",
            CampaignId = "campaign1",
        };
        var facts = OutboundRulesKit.Facts(place).With(fact is null
            ? OutboundFact.Unavailable(OutboundFactKeys.Abandonment, "answers")
            : OutboundFact.Known(OutboundFactKeys.Abandonment, fact));

        return new OutboundRuleEvaluator([new AbandonmentRule()]).Evaluate(OutboundRulesKit.RuleSet, request, new OutboundFacts(facts), _nowUtc);
    }
}
