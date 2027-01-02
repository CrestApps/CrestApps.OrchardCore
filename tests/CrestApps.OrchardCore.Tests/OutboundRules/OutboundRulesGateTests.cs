using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;
using static CrestApps.OrchardCore.Tests.OutboundRules.OutboundRulesKit;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// The gate on a real store: one record for an attempt, one use of a permit, and a refusal whenever something fails.
/// </summary>
public sealed class OutboundRulesGateTests
{
    [Fact]
    public async Task AContact_IsDecided_Confirmed_AndMadeOnce()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();

        // Act
        var decision = await node.Gate.DecideAsync(Selling(), cancellationToken);
        var confirmation = await node.Gate.ConfirmAsync("attempt-1", cancellationToken: cancellationToken);
        await node.Guard.UseAsync(OutboundLeg.ToNumber(confirmation.Permit), ConsentChannels.Phone, OwnNumber, cancellationToken);
        await node.Reporter.ReportAsync(confirmation.Permit, OutboundAttemptState.Accepted, "call-1", cancellationToken);
        var again = await Assert.ThrowsAsync<OutboundPermitException>(
            () => node.Guard.UseAsync(OutboundLeg.ToNumber(confirmation.Permit), ConsentChannels.Phone, OwnNumber, cancellationToken));
        var another = await node.Gate.ConfirmAsync("attempt-1", cancellationToken: cancellationToken);

        // Assert
        Assert.True(decision.IsAllowed);
        Assert.Equal(OutboundPermitProblem.AlreadyUsed, again.Problem);
        Assert.Equal(OutboundReasonCodes.AttemptAlreadyUsed, another.Decision.ReasonCode);
        Assert.Null(another.Permit);

        var record = Assert.Single(await site.ListAsync(cancellationToken));
        Assert.Equal(OutboundAttemptState.Accepted, record.AttemptState);
        Assert.Equal("call-1", record.ProviderReference);
        Assert.Equal(site.NowUtc, record.AttemptedUtc);
        Assert.NotEmpty(record.Facts);
        Assert.Contains(record.Results, result => result.RuleId == "us-fl-hours");
    }

    [Fact]
    public async Task TwoServersThatDecideAboutOneAttempt_ShareOneRecord()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        var nodes = Enumerable.Range(0, 6).Select(_ => site.CreateNode()).ToArray();

        // Act
        await Task.WhenAll(nodes.Select(node => Task.Run(() => node.Gate.DecideAsync(Selling(), cancellationToken), cancellationToken)));

        // Assert
        Assert.Single(await site.ListAsync(cancellationToken));

        foreach (var node in nodes)
        {
            await node.DisposeAsync();
        }
    }

    [Fact]
    public async Task APermitUsedOnTwoServers_WorksOnce()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        var nodes = Enumerable.Range(0, 6).Select(_ => site.CreateNode()).ToArray();
        var confirmation = await nodes[0].Gate.AuthorizeAsync(Selling(), cancellationToken: cancellationToken);

        // Act
        var used = await Task.WhenAll(nodes.Select(node => Task.Run(async () =>
        {
            try
            {
                await node.Guard.UseAsync(OutboundLeg.ToNumber(confirmation.Permit), ConsentChannels.Phone, OwnNumber, cancellationToken);

                return true;
            }
            catch (OutboundPermitException)
            {
                return false;
            }
        }, cancellationToken)));

        // Assert
        Assert.Single(used, wasUsed => wasUsed);

        foreach (var node in nodes)
        {
            await node.DisposeAsync();
        }
    }

    [Fact]
    public async Task APermit_EndsWhenItSays_AndANewerOneTakesItsPlace()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        var first = (await node.Gate.AuthorizeAsync(Selling(), cancellationToken: cancellationToken)).Permit;
        var second = (await node.Gate.AuthorizeAsync(Selling(), cancellationToken: cancellationToken)).Permit;

        // Act
        var replaced = await UseAsync(first);
        site.NowUtc = second.ExpiresUtc;
        var expired = await UseAsync(second);

        // Assert
        Assert.Equal(OutboundPermitProblem.NotFound, replaced);
        Assert.Equal(OutboundPermitProblem.Expired, expired);
        Assert.Equal(TimeSpan.FromSeconds(30), second.ExpiresUtc - second.IssuedUtc);

        async Task<OutboundPermitProblem> UseAsync(OutboundPermit permit)
            => (await Assert.ThrowsAsync<OutboundPermitException>(
                () => node.Guard.UseAsync(OutboundLeg.ToNumber(permit), ConsentChannels.Phone, OwnNumber, cancellationToken))).Problem;
    }

    [Theory]
    [InlineData(ConsentChannels.Sms, "+12125550199", OutboundPermitProblem.OtherChannel)]
    [InlineData(ConsentChannels.Phone, "+12125550198", OutboundPermitProblem.CallerIdNotPermitted)]
    [InlineData(ConsentChannels.Phone, null, OutboundPermitProblem.CallerIdNotPermitted)]
    public async Task APermit_FitsOnlyItsOwnChannelAndNumber(string channel, string callerId, OutboundPermitProblem problem)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        var permit = (await node.Gate.AuthorizeAsync(Selling(), cancellationToken: cancellationToken)).Permit;

        // Act
        var exception = await Assert.ThrowsAsync<OutboundPermitException>(
            () => node.Guard.UseAsync(OutboundLeg.ToNumber(permit), channel, callerId is null ? default : PhoneNumbers.PhoneNumber.FromE164(callerId), cancellationToken));

        // Assert
        Assert.Equal(problem, exception.Problem);
    }

    [Fact]
    public async Task APermitGivenJustBeforeTheHoursEnd_EndsWithThem()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        site.NowUtc = Local("America/New_York", "2026-11-10T19:59:50");

        // Act
        var permit = (await node.Gate.AuthorizeAsync(Selling(), cancellationToken: cancellationToken)).Permit;

        // Assert: Florida's other time zone is an hour behind, and doesn't matter here.
        Assert.Equal(Local("America/New_York", "2026-11-10T20:00:00"), permit.ExpiresUtc);
    }

    [Fact]
    public async Task TheFourthCallToFloridaInADay_WaitsUntilADayAfterTheFirst()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        var first = site.NowUtc;

        for (var i = 1; i <= 3; i++)
        {
            await CallAsync(node, $"call-{i}", OutboundAttemptState.Accepted, cancellationToken);
            site.NowUtc = site.NowUtc.AddHours(1);
        }

        // Act
        var fourth = await node.Gate.AuthorizeAsync(Selling() with { AttemptKey = "call-4" }, cancellationToken: cancellationToken);
        site.NowUtc = first.AddHours(24);
        var nextDay = await node.Gate.AuthorizeAsync(Selling() with { AttemptKey = "call-4" }, cancellationToken: cancellationToken);

        // Assert
        Assert.Equal(OutboundReasonCodes.TooManyAttempts, fourth.Decision.ReasonCode);
        Assert.Equal(first.AddHours(24), fourth.Decision.NotBeforeUtc);
        Assert.True(nextDay.Decision.IsAllowed);
    }

    [Fact]
    public async Task ACallTheCarrierDidNotTake_DoesNotCount_AndOneNobodyKnowsAbout_Does()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        await CallAsync(node, "call-1", OutboundAttemptState.Accepted, cancellationToken);
        await CallAsync(node, "call-2", OutboundAttemptState.NotAccepted, cancellationToken);
        await CallAsync(node, "call-3", OutboundAttemptState.Unknown, cancellationToken);

        // Act
        var third = await CallAsync(node, "call-4", OutboundAttemptState.Accepted, cancellationToken);
        var fourth = await node.Gate.AuthorizeAsync(Selling() with { AttemptKey = "call-5" }, cancellationToken: cancellationToken);

        // Assert
        Assert.True(third.IsAllowed);
        Assert.Equal(OutboundReasonCodes.TooManyAttempts, fourth.Decision.ReasonCode);
    }

    [Fact]
    public async Task ServersThatRaceForTheLastCallACapAllows_GetOnePermit()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        var nodes = Enumerable.Range(0, 6).Select(_ => site.CreateNode()).ToArray();
        await CallAsync(nodes[0], "call-1", OutboundAttemptState.Accepted, cancellationToken);
        await CallAsync(nodes[0], "call-2", OutboundAttemptState.Accepted, cancellationToken);

        // Act
        var confirmations = await Task.WhenAll(nodes.Select((node, index) => Task.Run(
            () => node.Gate.AuthorizeAsync(Selling() with { AttemptKey = $"race-{index}" }, cancellationToken: cancellationToken), cancellationToken)));

        // Assert
        Assert.Single(confirmations, confirmation => confirmation.Permit is not null);

        foreach (var node in nodes)
        {
            await node.DisposeAsync();
        }
    }

    [Fact]
    public async Task ARering_ShowsTheSameAttempt_AndCountsOnce()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        await CallAsync(node, "call-1", OutboundAttemptState.Accepted, cancellationToken);

        // Act
        var repeat = await node.Gate.ConfirmAsync("call-1", new OutboundConfirmOptions { IsRepeat = true }, cancellationToken);
        await node.Guard.UseAsync(OutboundLeg.ToNumber(repeat.Permit), ConsentChannels.Phone, OwnNumber, cancellationToken);
        var attempts = await node.Decisions.ListAttemptsAsync([Destination.Value], null, site.NowUtc.AddDays(-1), site.NowUtc, "other", cancellationToken);

        // Assert
        Assert.Single(attempts);
    }

    [Fact]
    public async Task APathNobodyRegistered_OrAPurposeItMayNotHave_IsRefused()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        site.Sources.Add("only-codes", source =>
        {
            source.DefaultPurpose = ConsentPurposes.SecurityCode;
            source.PermittedPurposes.Add(ConsentPurposes.SecurityCode);
        });
        await using var node = site.CreateNode();

        // Act
        var unknown = await node.Gate.AuthorizeAsync(Selling() with { SourceKey = "nobody" }, cancellationToken: cancellationToken);
        var wrongPurpose = await node.Gate.AuthorizeAsync(Selling() with { AttemptKey = "a", SourceKey = "only-codes" }, cancellationToken: cancellationToken);
        var wrongChannel = await node.Gate.AuthorizeAsync(Selling() with { AttemptKey = "b", Channel = ConsentChannels.Sms }, cancellationToken: cancellationToken);

        // Assert
        Assert.Equal(OutboundReasonCodes.SourceNotRegistered, unknown.Decision.ReasonCode);
        Assert.Equal(OutboundReasonCodes.SourceNotPermitted, wrongPurpose.Decision.ReasonCode);
        Assert.Equal(OutboundReasonCodes.SourceNotPermitted, wrongChannel.Decision.ReasonCode);
    }

    [Fact]
    public async Task WhenTheStoreFails_NothingIsAllowed()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        site.IsStoreBroken = true;
        await using var node = site.CreateNode();

        // Act
        var decided = await node.Gate.DecideAsync(Selling(), cancellationToken);
        var confirmed = await node.Gate.ConfirmAsync("attempt-1", cancellationToken: cancellationToken);
        var authorized = await node.Gate.AuthorizeAsync(Selling(), cancellationToken: cancellationToken);

        // Assert
        Assert.All([decided, confirmed.Decision, authorized.Decision], decision => Assert.Equal(OutboundReasonCodes.GateUnavailable, decision.ReasonCode));
        Assert.Null(confirmed.Permit);
        Assert.Null(authorized.Permit);
    }

    [Theory]
    [MemberData(nameof(FactsThatCanFail))]
    public async Task WhenAFactCannotBeRead_NothingIsAllowed(string key)
    {
        // Arrange: every fact a rule of an automated marketing call to Florida reads.
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        var consent = Agreed(new ConsentGrantFact
        {
            GrantId = "grant",
            Kind = ConsentGrantKind.ExpressWritten,
            Channel = ConsentChannels.Phone,
            Purposes = [ConsentPurposes.Marketing],
            Technologies = [nameof(OutboundTechnology.ArtificialVoice), nameof(OutboundTechnology.AutomatedDialing)],
        });
        site.Facts = Facts("US-FL").With(consent);
        await using var node = site.CreateNode();
        var request = Selling(OutboundTechnology.AutomatedDialing | OutboundTechnology.AIConversation);
        var before = await node.Gate.PreviewAsync(request, cancellationToken: cancellationToken);

        // Act
        site.Facts = site.Facts.With(OutboundFact.Unavailable(key, "gone"));
        var confirmation = await node.Gate.AuthorizeAsync(request, cancellationToken: cancellationToken);

        // Assert
        Assert.True(before.IsAllowed, before.ReasonCode);
        Assert.False(confirmation.Decision.IsAllowed);
        Assert.Null(confirmation.Permit);
    }

    public static TheoryData<string> FactsThatCanFail()
        =>
        [
            OutboundFactKeys.SiteRules,
            OutboundFactKeys.Location,
            OutboundFactKeys.OptOut,
            OutboundFactKeys.ConsentGrants,
            OutboundFactKeys.CallerId,
            OutboundFactKeys.ReassignedNumber,
            OutboundFactKeys.OwnHours,
        ];

    [Fact]
    public async Task APreview_LeavesNothingBehind()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();

        // Act
        var now = await node.Gate.PreviewAsync(Selling(), cancellationToken: cancellationToken);
        var atNight = await node.Gate.PreviewAsync(Selling(), new OutboundPreviewOptions { AtUtc = Local("America/New_York", "2026-11-10T23:00:00") }, cancellationToken);

        // Assert
        Assert.True(now.IsAllowed);
        Assert.Equal(OutboundOutcome.NotBefore, atNight.Outcome);
        Assert.Empty(await site.ListAsync(cancellationToken));
    }

    [Fact]
    public async Task AnOverride_LetsAPersonMakeThatOneContact_AndNeverAMachine()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        site.NowUtc = Local("America/New_York", "2026-11-10T21:30:00");
        var refused = await node.Gate.DecideAsync(Selling(), cancellationToken);
        await node.Decisions.SaveAsync("attempt-1", create: null, record =>
        {
            record.Overrides = [.. refused.Results
                .Where(result => result.Outcome != OutboundOutcome.Allowed)
                .Select(result => new OutboundOverride { RuleId = result.RuleId, Destination = Destination, Reason = "They asked me to call.", UserId = "user", ExpiresUtc = site.NowUtc.AddMinutes(10) })];

            return true;
        }, cancellationToken);

        // Act
        var overridden = await node.Gate.ConfirmAsync("attempt-1", cancellationToken: cancellationToken);
        var otherAttempt = await node.Gate.AuthorizeAsync(Selling() with { AttemptKey = "attempt-2" }, cancellationToken: cancellationToken);
        var machine = await node.Gate.AuthorizeAsync(Selling(OutboundTechnology.AutomatedDialing), cancellationToken: cancellationToken);

        // Assert
        Assert.False(refused.IsAllowed);
        Assert.NotNull(overridden.Permit);
        Assert.Contains(overridden.Decision.Results, result => result.Overridden);
        Assert.Null(otherAttempt.Permit);
        Assert.Null(machine.Permit);
    }

    [Fact]
    public async Task ADutyNobodyReported_IsFlagged()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        var request = Selling() with { IsRecorded = true };
        var permit = (await node.Gate.AuthorizeAsync(request, cancellationToken: cancellationToken)).Permit;
        await node.Guard.UseAsync(OutboundLeg.ToNumber(permit), ConsentChannels.Phone, OwnNumber, cancellationToken);

        // Act
        await node.Reporter.ReportDoneAsync(permit.AttemptKey, OutboundObligationKinds.DiscloseRecording, cancellationToken);
        await node.Reporter.ReportEndedAsync(permit.AttemptKey, wasAnswered: true, cancellationToken);

        // Assert
        Assert.True(permit.Requires(OutboundObligationKinds.RecordingConsentOfAll));
        Assert.Equal([OutboundObligationKinds.RecordingConsentOfAll], Assert.Single(await site.ListAsync(cancellationToken)).MissedObligations);
    }

    [Fact]
    public async Task ARuleThatFails_IsNamedInTheRecord()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        site.Evaluator = new OutboundRuleEvaluator([new FailingRule()]);
        await using var node = site.CreateNode();

        // Act
        var confirmation = await node.Gate.AuthorizeAsync(Selling(), cancellationToken: cancellationToken);

        // Assert
        Assert.Null(confirmation.Permit);
        Assert.Equal("failing", Assert.Single(await site.ListAsync(cancellationToken)).RuleId);
    }

    private static async Task<OutboundDecision> CallAsync(OutboundRulesSite.Node node, string attemptKey, OutboundAttemptState state, CancellationToken cancellationToken)
    {
        var confirmation = await node.Gate.AuthorizeAsync(Selling() with { AttemptKey = attemptKey }, cancellationToken: cancellationToken);

        Assert.True(confirmation.Decision.IsAllowed, confirmation.Decision.ReasonCode);
        await node.Guard.UseAsync(OutboundLeg.ToNumber(confirmation.Permit), ConsentChannels.Phone, OwnNumber, cancellationToken);
        await node.Reporter.ReportAsync(confirmation.Permit, state, cancellationToken: cancellationToken);

        return confirmation.Decision;
    }

    private sealed class FailingRule : IOutboundRule
    {
        public string Name => "failing";

        public string Family => OutboundRuleFamilies.Hours;

        public IReadOnlyCollection<string> FactKeys => [];

        public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
            => throw new InvalidOperationException();
    }
}
