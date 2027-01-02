using CrestApps.Core.Security;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Settings;
using static CrestApps.OrchardCore.Tests.OutboundRules.OutboundRulesKit;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// Covers past decisions that are made again: with the rules of their time nothing changes, and with corrected rules
/// exactly the decisions the correction is about do.
/// </summary>
public sealed class OutboundAuditsTests
{
    private const string FloridaHours = "US-FL/us-fl-hours.json";

    private SiteSettings _settings = new();

    [Fact]
    public async Task WithTheRulesOfThatTime_EveryDecisionIsTheSame_AlsoAfterAnUpdateBroughtOthers()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        await DecideThroughTheDayAsync(site, node, cancellationToken);
        site.RuleSet = WithFloridaClosingAt("19:00:00");

        // Act
        await using var later = site.CreateNode();
        var audit = await RunAsync(site, later, OutboundAuditRules.OfThatTime, cancellationToken);

        // Assert
        Assert.Equal(OutboundCheckState.Done, audit.State);
        Assert.Equal((48, 0, 0), (audit.Checked, audit.Different, audit.Skipped));
        Assert.Empty(audit.Findings);
    }

    [Fact]
    public async Task WithACorrectedClosingHour_ExactlyTheCallsOfThatHourAreListed()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        var decisions = await DecideThroughTheDayAsync(site, node, cancellationToken);
        site.RuleSet = WithFloridaClosingAt("19:00:00");

        // Act
        await using var later = site.CreateNode();
        var audit = await RunAsync(site, later, OutboundAuditRules.Today, cancellationToken);

        // Assert
        var (from, to) = (Local("America/New_York", "2026-11-10T19:00"), Local("America/New_York", "2026-11-10T20:00"));
        string[] expected = [.. decisions.Where(item => item.DecidedUtc >= from && item.DecidedUtc < to).Select(item => item.DecisionId)];

        Assert.Equal(2, expected.Length);
        Assert.Equal(expected.Order(StringComparer.Ordinal), audit.Findings.Select(finding => finding.DecisionId).Order(StringComparer.Ordinal));
        Assert.Equal((48, 2, 0), (audit.Checked, audit.Different, audit.MadeAndNotAllowed));

        var group = Assert.Single(audit.Groups);
        Assert.Equal(("campaign-1", 2), (group.CampaignId, group.Count));
        Assert.Equal(OutboundOutcome.Allowed, group.Was.Outcome);
        Assert.Equal((OutboundOutcome.NotBefore, "us-fl-hours", "US-FL", OutboundReasonCodes.OutsideHours), (group.Now.Outcome, group.Now.RuleId, group.Now.Jurisdiction, group.Now.ReasonCode));
    }

    [Fact]
    public async Task AContactThatWasMade_AndWouldntBeAllowed_IsCountedApart()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        site.NowUtc = Local("America/New_York", "2026-11-10T19:30");
        var call = Selling();
        var confirmation = await node.Gate.AuthorizeAsync(call, cancellationToken: cancellationToken);
        await node.Guard.UseAsync(OutboundLeg.ToNumber(confirmation.Permit, OutboundLegRoles.Destination), call.Channel, call.CallerId, cancellationToken);
        await node.Reporter.ReportAsync(confirmation.Permit, OutboundAttemptState.Accepted, cancellationToken: cancellationToken);
        site.RuleSet = WithFloridaClosingAt("19:00:00");

        // Act
        var audit = await RunAsync(site, node, OutboundAuditRules.Today, cancellationToken);

        // Assert
        Assert.Equal((1, 1, 1), (audit.Checked, audit.Different, audit.MadeAndNotAllowed));
        Assert.True(Assert.Single(audit.Findings).WasMade);
    }

    [Fact]
    public async Task ADecisionSetAside_IsComparedByWhatTheRulesSaid()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        site.NowUtc = Local("America/New_York", "2026-11-10T21:30");
        var refused = (await node.Gate.AuthorizeAsync(Selling(), cancellationToken: cancellationToken)).Decision;
        await node.Decisions.SaveAsync(refused.AttemptKey, create: null, record =>
        {
            record.Overrides =
            [
                .. refused.OverridableResults.Select(result => new OutboundOverride
                {
                    RuleId = result.RuleId,
                    Destination = Destination,
                    ExpiresUtc = site.NowUtc.AddMinutes(15),
                }),
            ];

            return true;
        }, cancellationToken);
        var made = await node.Gate.AuthorizeAsync(Selling(), cancellationToken: cancellationToken);

        // Act
        var audit = await RunAsync(site, node, OutboundAuditRules.OfThatTime, cancellationToken);

        // Assert
        Assert.True(made.Decision.IsAllowed);
        Assert.Equal((1, 0), (audit.Checked, audit.Different));
    }

    [Fact]
    public async Task WhatCantBeMadeAgain_IsCountedAsSkipped()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        await node.Gate.DecideAsync(Selling(), cancellationToken);
        await node.Gate.DecideAsync(Selling() with { AttemptKey = "attempt-2" }, cancellationToken);
        await node.Gate.DecideAsync(Selling() with { AttemptKey = "attempt-3", SourceKey = "nobody" }, cancellationToken);
        await node.Decisions.SaveAsync("attempt-2", create: null, record =>
        {
            record.Erase("hash");

            return true;
        }, cancellationToken);

        // Act
        var audit = await RunAsync(site, node, OutboundAuditRules.Today, cancellationToken);

        // Assert
        Assert.Equal((1, 2, 0), (audit.Checked, audit.Skipped, audit.Different));
    }

    [Fact]
    public async Task TodaysReviews_CountWithTodaysRules_AndTheOldOnesWithTheRulesOfThatTime()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        site.Facts = Facts("US-FL").With(Site(rules => rules.Confirmations = []));
        await node.Gate.DecideAsync(Selling(OutboundTechnology.AutomatedDialing), cancellationToken);
        await ConfirmEveryRuleAsync(site);

        // Act
        var then = await RunAsync(site, node, OutboundAuditRules.OfThatTime, cancellationToken);
        var today = await RunAsync(site, node, OutboundAuditRules.Today, cancellationToken);

        // Assert
        Assert.Equal((1, 0), (then.Checked, then.Different));
        Assert.Equal((1, 1), (today.Checked, today.Different));
    }

    [Fact]
    public async Task OnlyTheDaysAndTheWayOfContactAsked_AreChecked()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        site.Sources.Add("other", source => source.Technology = OutboundTechnology.HumanDialed);
        await using var node = site.CreateNode();
        await node.Gate.DecideAsync(Selling(), cancellationToken);
        await node.Gate.DecideAsync(Selling() with { AttemptKey = "attempt-2", SourceKey = "other" }, cancellationToken);
        site.NowUtc = site.NowUtc.AddDays(1);
        await node.Gate.DecideAsync(Selling() with { AttemptKey = "attempt-3" }, cancellationToken);

        // Act
        var audit = await RunAsync(site, node, OutboundAuditRules.Today, cancellationToken, audit =>
        {
            audit.ToUtc = site.NowUtc;
            audit.SourceKey = OutboundRulesSite.SourceKey;
        });

        // Assert
        Assert.Equal(1, audit.Checked);
    }

    [Fact]
    public async Task TheRules_AreKeptOnce_AndReadBackTheSame()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();

        // Act
        await node.Gate.DecideAsync(Selling(), cancellationToken);
        await node.Gate.DecideAsync(Selling() with { AttemptKey = "attempt-2" }, cancellationToken);
        site.RuleSet = WithFloridaClosingAt("19:00:00");
        await using var later = site.CreateNode();
        var found = await later.RuleSets.FindAsync(RuleSet.Version, cancellationToken);

        // Assert
        Assert.NotSame(RuleSet, found);
        Assert.Equal(RuleSet.Version, found.Version);
        Assert.Equal(RuleSet.Definitions.Select(rule => (rule.Id, rule.Hash)), found.Definitions.Select(rule => (rule.Id, rule.Hash)));
        Assert.Equal(RuleSet.Jurisdictions.Select(place => (place.Code, place.Hash)), found.Jurisdictions.Select(place => (place.Code, place.Hash)));
        Assert.Equal(OutboundRuleSetReader.Write(RuleSet), OutboundRuleSetReader.Write(found));
        Assert.Null(await later.RuleSets.FindAsync("another", cancellationToken));
    }

    private static async Task<List<OutboundDecision>> DecideThroughTheDayAsync(OutboundRulesSite site, OutboundRulesSite.Node node, CancellationToken cancellationToken)
    {
        var decisions = new List<OutboundDecision>();

        for (var index = 0; index < 48; index++)
        {
            site.NowUtc = Local("America/New_York", "2026-11-10T00:00").AddMinutes(30 * index);
            decisions.Add(await node.Gate.DecideAsync(Selling() with
            {
                AttemptKey = $"attempt-{index}",
                CampaignId = "campaign-1",
                Destination = PhoneNumber.FromE164($"+1305555{index + 100:0000}"),
            }, cancellationToken));
        }

        return decisions;
    }

    private static OutboundRuleSet WithFloridaClosingAt(string time)
        => OutboundRuleSetReader.Read(EmbeddedOutboundRuleSetProvider.ReadFiles().ToDictionary(
            file => file.Key,
            file => file.Key == FloridaHours ? file.Value.Replace("20:00:00", time, StringComparison.Ordinal) : file.Value,
            StringComparer.Ordinal));

    private async Task<OutboundAudit> RunAsync(
        OutboundRulesSite site,
        OutboundRulesSite.Node node,
        OutboundAuditRules rules,
        CancellationToken cancellationToken,
        Action<OutboundAudit> change = null)
    {
        var audit = new OutboundAudit { Rules = rules, FromUtc = site.NowUtc.AddDays(-7), ToUtc = site.NowUtc.AddDays(7) };
        change?.Invoke(audit);
        await node.Audits.StartAsync(audit, cancellationToken);

        var step = new OutboundAuditStep(
            node.Audits,
            new OutboundReplayer(site.Evaluator, Options.Create(new OutboundRulesOptions())),
            node.RuleSets,
            CreateConfirmations(),
            TimeProvider.System,
            NullLogger<OutboundAuditStep>.Instance,
            new PassThroughStringLocalizer<OutboundAuditStep>());

        await new ResumableSteps(site.PendingSteps).RunPendingAsync([step], NullLogger.Instance, cancellationToken);

        Assert.False(await new ResumableSteps(site.PendingSteps).IsPendingAsync(OutboundAuditStep.StepName));

        return await node.Audits.FindAsync(audit.ItemId, cancellationToken);
    }

    private async Task ConfirmEveryRuleAsync(OutboundRulesSite site)
        => await CreateConfirmations().SaveAsync(
        [
            .. site.RuleSet.Definitions.Select(rule => (rule.Id, rule.Hash))
                .Concat(site.RuleSet.Jurisdictions.Select(place => (Id: place.Code, place.Hash)))
                .Select(rule => new OutboundRuleConfirmation
                {
                    RuleId = rule.Id,
                    RuleHash = rule.Hash,
                    Reviewer = "A lawyer",
                    Reference = "Letter 1",
                    ReviewDue = DateOnly.FromDateTime(site.NowUtc).AddYears(1),
                    ConfirmedUtc = site.NowUtc,
                }),
        ]);

    private OutboundRuleConfirmationStore CreateConfirmations()
    {
        var hasher = new Mock<IKeyedHasher>();
        hasher.Setup(item => item.Hash(It.IsAny<string>(), It.IsAny<string>())).Returns("seal");

        var service = new Mock<ISiteService>();
        service.Setup(item => item.LoadSiteSettingsAsync()).ReturnsAsync(() => _settings);
        service.Setup(item => item.GetSiteSettingsAsync()).ReturnsAsync(() => _settings);
        service.Setup(item => item.UpdateSiteSettingsAsync(It.IsAny<ISite>())).Callback((ISite changed) => _settings = new SiteSettings { Properties = ((SiteSettings)changed).Properties });

        return new OutboundRuleConfirmationStore(service.Object, hasher.Object);
    }
}
