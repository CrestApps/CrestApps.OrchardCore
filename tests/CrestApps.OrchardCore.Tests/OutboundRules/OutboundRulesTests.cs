using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using static CrestApps.OrchardCore.Tests.OutboundRules.OutboundRulesKit;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// What each rule but the hours says about a contact.
/// </summary>
public sealed class OutboundRulesTests
{
    private static readonly DateTime _nowUtc = new(2026, 11, 10, 17, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(null, OutboundReasonCodes.ConsentMissing)]
    [InlineData("weak", OutboundReasonCodes.ConsentTooWeak)]
    [InlineData("seller", OutboundReasonCodes.ConsentForAnotherSeller)]
    [InlineData("channel", OutboundReasonCodes.ConsentForAnotherChannel)]
    [InlineData("purpose", OutboundReasonCodes.ConsentForAnotherPurpose)]
    [InlineData("ended", OutboundReasonCodes.ConsentEnded)]
    [InlineData("revoked", OutboundReasonCodes.ConsentRevoked)]
    [InlineData("wording", OutboundReasonCodes.ConsentLacksTechnology)]
    [InlineData("good", null)]
    public void AnAiCall_NeedsAWrittenConsentThatNamesIt(string grant, string reason)
    {
        // Arrange
        var given = Written();

        switch (grant)
        {
            case "weak": given.Kind = ConsentGrantKind.Express; break;
            case "seller": given.Seller = "another-company"; break;
            case "channel": given.Channel = ConsentChannels.Sms; break;
            case "purpose": given.Purposes = [ConsentPurposes.Informational]; break;
            case "ended": given.EndsUtc = _nowUtc; break;
            case "revoked": given.RevokedUtc = _nowUtc.AddDays(-1); break;
            case "wording": given.Technologies = []; break;
        }

        // Act
        var decision = Evaluate(Selling(OutboundTechnology.AIConversation), Facts("US-GA").With(grant is null ? Agreed() : Agreed(given)), _nowUtc);

        // Assert
        Assert.Equal(reason is null, decision.IsAllowed);
        Assert.Equal(reason ?? OutboundReasonCodes.Passed, decision.Results.Single(result => result.RuleId == "us-consent-voice-marketing").ReasonCode);
    }

    [Theory]
    [InlineData(OutboundTechnology.HumanDialed, OutboundOutcome.Allowed)]
    [InlineData(OutboundTechnology.AutomatedDialing, OutboundOutcome.NotBefore)]
    public void AMessageThatMayBeAStop_HoldsMachinesUntilAPersonReadIt(OutboundTechnology technology, OutboundOutcome outcome)
    {
        // Arrange
        var facts = Facts("US-FL").With(OutboundFact.Known(OutboundFactKeys.OptOut, new OptOutFact { IsWaitingToBeRead = true }));

        // Act
        var result = Evaluate(Selling(technology), facts, _nowUtc).Results.Single(item => item.RuleId == "opt-out");

        // Assert
        Assert.Equal(outcome, result.Outcome);
        Assert.Equal(OutboundReasonCodes.PossibleStop, outcome == OutboundOutcome.Allowed ? result.Detail : result.ReasonCode);
    }

    [Fact]
    public void AHandDialedCall_NeedsNoConsentWhereNoRuleAsksForOne()
    {
        // Act & Assert
        Assert.True(Evaluate(Selling(), Facts("US-GA"), _nowUtc).IsAllowed);
        Assert.True(Evaluate(Selling(), Facts("US-FL"), _nowUtc).IsAllowed);
        Assert.Equal(OutboundReasonCodes.ConsentMissing, Evaluate(Selling(OutboundTechnology.AutomatedDialing), Facts("US-FL"), _nowUtc).ReasonCode);
    }

    [Theory]
    [InlineData("purchase", "2024-11-10T17:00:01", true)]
    [InlineData("purchase", "2024-11-10T17:00:00", false)]
    [InlineData("inquiry", "2026-05-10T17:00:01", true)]
    [InlineData("inquiry", "2026-05-10T17:00:00", false)]
    [InlineData("friendship", "2026-11-01T00:00:00", false)]
    public void AnImpliedConsentToTextsInCanada_EndsWithItsTime(string basis, string givenUtc, bool isAllowed)
    {
        // Arrange
        var grant = Written();
        grant.Kind = ConsentGrantKind.Implied;
        grant.Basis = basis;
        grant.Channel = ConsentChannels.Sms;
        grant.GivenUtc = DateTime.Parse(givenUtc, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);

        // Act
        var decision = Evaluate(Selling(channel: ConsentChannels.Sms), Facts("CA-ON").With(Agreed(grant)), _nowUtc);

        // Assert
        Assert.Equal(isAllowed, decision.IsAllowed);
    }

    [Theory]
    [InlineData(ConsentChannels.Phone, OutboundTechnology.AutomatedDialing | OutboundTechnology.AIConversation, ConsentPurposes.Marketing, false)]
    [InlineData(ConsentChannels.Phone, OutboundTechnology.HumanDialed, ConsentPurposes.Marketing, true)]
    [InlineData(ConsentChannels.Sms, OutboundTechnology.HumanDialed, ConsentPurposes.Marketing, false)]
    [InlineData(ConsentChannels.Sms, OutboundTechnology.HumanDialed, ConsentPurposes.ComplianceReply, true)]
    [InlineData(ConsentChannels.Sms, OutboundTechnology.BulkMessage, ConsentPurposes.SecurityCode, true)]
    public void AStopByText_ReachesTheChannelsTheRuleNames(string channel, OutboundTechnology technology, string purpose, bool mayContact)
    {
        // Arrange
        var stop = OutboundFact.Known(OutboundFactKeys.OptOut, new OptOutFact { Stops = [new OptOutEntry { Channel = ConsentChannels.Sms, Source = "crm" }] });

        // Act
        var decision = Evaluate(Selling(technology, channel) with { Purpose = purpose }, Facts("US-GA").With(stop), _nowUtc);

        // Assert
        Assert.Equal(mayContact, !decision.Results.Any(result => result.ReasonCode == OutboundReasonCodes.OptedOut));
    }

    [Fact]
    public void AStopInACall_ReachesNoTextWhereTheLawIsAboutTextsOnly()
    {
        // Arrange
        var stop = OutboundFact.Known(OutboundFactKeys.OptOut, new OptOutFact { Stops = [new OptOutEntry { Channel = ConsentChannels.Phone, Source = "crm" }] });
        var text = Selling(OutboundTechnology.BulkMessage, ConsentChannels.Sms);

        // Act
        var inCanada = Evaluate(text, Facts("CA-ON").With(stop), _nowUtc);
        var inTheUnitedStates = Evaluate(text, Facts("US-GA").With(stop), _nowUtc);

        // Assert
        Assert.DoesNotContain(inCanada.Results, result => result.ReasonCode == OutboundReasonCodes.OptedOut);
        Assert.Contains(inTheUnitedStates.Results, result => result.ReasonCode == OutboundReasonCodes.OptedOut);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("AutomatedDialing", false)]
    [InlineData("AutomatedDialing,ArtificialVoice", true)]
    public void ACallNobodySaysHowItIsMade_KeepsTheRulesForEveryTechnology(string named, bool isAllowed)
    {
        // Arrange
        var consent = Written();
        consent.Technologies = named?.Split(',') ?? [];

        // Act
        var decision = Evaluate(Selling(OutboundTechnology.None), Facts("US-GA").With(named is null ? Agreed() : Agreed(consent)), _nowUtc);

        // Assert
        Assert.Equal(isAllowed, decision.IsAllowed);
    }

    [Fact]
    public void ASiteCanMakeAStopReachEveryChannel()
    {
        // Arrange
        var facts = Facts("US-GA")
            .With(Site(site => site.StopAppliesToEveryChannel = true))
            .With(OutboundFact.Known(OutboundFactKeys.OptOut, new OptOutFact { Stops = [new OptOutEntry { Channel = ConsentChannels.Sms }] }));

        // Act & Assert
        Assert.Equal(OutboundReasonCodes.OptedOut, Evaluate(Selling(), facts, _nowUtc).ReasonCode);
    }

    [Theory]
    [InlineData(CallerIdOwnership.Owned, true, true, null)]
    [InlineData(CallerIdOwnership.Owned, false, true, OutboundReasonCodes.CallerIdMissing)]
    [InlineData(CallerIdOwnership.NotOwned, false, true, OutboundReasonCodes.CallerIdNotOwned)]
    [InlineData(CallerIdOwnership.NotOwned, false, false, null)]
    [InlineData(CallerIdOwnership.OriginalCaller, false, true, null)]
    public void TheNumberToShow_IsOneOfTheSites(CallerIdOwnership ownership, bool canBeCalledBack, bool hasList, string reason)
    {
        // Arrange
        var callerId = OutboundFact.Known(OutboundFactKeys.CallerId, new CallerIdFact { IsGiven = true, Ownership = ownership, CanBeCalledBack = canBeCalledBack, HasNumberList = hasList });

        // Act
        var decision = Evaluate(Selling(), Facts("US-GA").With(callerId), _nowUtc);

        // Assert
        Assert.Equal(reason is null, decision.IsAllowed);
        Assert.Equal(reason ?? OutboundReasonCodes.Passed, decision.ReasonCode);
    }

    [Theory]
    [InlineData(SenderRegistrationState.Registered, 0, true)]
    [InlineData(SenderRegistrationState.NotRegistered, 0, false)]
    [InlineData(SenderRegistrationState.Pending, 0, false)]
    [InlineData(SenderRegistrationState.Registered, 24, true)]
    [InlineData(SenderRegistrationState.Registered, 25, false)]
    public void ATextFromALongCode_NeedsItsRegistration(SenderRegistrationState state, int hoursOld, bool isAllowed)
    {
        // Arrange
        var registration = OutboundFact.Known(OutboundFactKeys.SenderRegistration, new SenderRegistrationFact
        {
            State = state,
            AsOfUtc = _nowUtc.AddHours(-hoursOld),
            IsLastKnown = hoursOld > 0,
        });

        // Act & Assert
        Assert.Equal(isAllowed, Evaluate(Selling(channel: ConsentChannels.Sms), Facts("US-GA").With(registration), _nowUtc).IsAllowed);
    }

    [Theory]
    [InlineData(ReassignedNumberAnswer.No, 0, OutboundOutcome.Allowed)]
    [InlineData(ReassignedNumberAnswer.NoData, 0, OutboundOutcome.Allowed)]
    [InlineData(ReassignedNumberAnswer.Yes, 0, OutboundOutcome.Refused)]
    [InlineData(ReassignedNumberAnswer.No, 31, OutboundOutcome.NotBefore)]
    public void ANumberSomebodyElseHasNow_IsNotCalledByAMachine(ReassignedNumberAnswer answer, int daysOld, OutboundOutcome outcome)
    {
        // Arrange
        var fact = OutboundFact.Known(OutboundFactKeys.ReassignedNumber, new ReassignedNumberFact { Answer = answer, AskedUtc = _nowUtc.AddDays(-daysOld) });

        // Act & Assert
        Assert.Equal(outcome, Evaluate(Selling(OutboundTechnology.AutomatedDialing), Facts("US-GA").With(fact), _nowUtc).Outcome);
    }

    [Theory]
    [InlineData(5 / 1440d, true, null)]
    [InlineData(30, true, null)]
    [InlineData(40, true, OutboundReasonCodes.CallbackTooOld)]
    [InlineData(1, false, OutboundReasonCodes.CallbackNotRequested)]
    public void ACallback_IsAnswersARequestForThatNumberAndIsNotTooLate(double daysAgo, bool sameNumber, string reason)
    {
        // Arrange: nobody agreed to anything, and it is late at night. The person asked to be called.
        var request = Selling(OutboundTechnology.AutomatedDialing) with
        {
            Purpose = ConsentPurposes.RequestedCallback,
            CallbackRequest = new OutboundCallbackRequest { RequestedUtc = _nowUtc.AddDays(-daysAgo), Number = sameNumber ? Destination : OwnNumber },
        };

        // Act
        var decision = Evaluate(request, Facts("US-FL"), _nowUtc);

        // Assert
        Assert.Equal(reason ?? OutboundReasonCodes.Passed, decision.ReasonCode);
    }

    [Fact]
    public void ACallBetweenStates_KeepsTheStricterRecordingDuty()
    {
        // Act
        var strict = Evaluate(Selling() with { IsRecorded = true }, Facts("US-GA", "US-CA"), _nowUtc);
        var loose = Evaluate(Selling() with { IsRecorded = true }, Facts("US-GA"), _nowUtc);

        // Assert
        Assert.Contains(strict.Obligations, obligation => obligation.Kind == OutboundObligationKinds.RecordingConsentOfAll);
        Assert.Empty(loose.Obligations);
    }

    [Fact]
    public void AnAiCall_AlwaysSaysWhatItIs()
    {
        // Act
        var decision = Evaluate(Selling(OutboundTechnology.AIConversation), Facts("US-GA").With(Agreed(Written())), _nowUtc);

        // Assert
        Assert.Equal(
            [OutboundObligationKinds.DiscloseArtificialVoice, OutboundObligationKinds.IdentifyCaller, OutboundObligationKinds.OptOutMechanism],
            decision.Obligations.Select(obligation => obligation.Kind).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AMarketingText_SaysWhoSendsItAndHowToStopIt()
    {
        // Act
        var marketing = Evaluate(Selling(channel: ConsentChannels.Sms), Facts("US-GA"), _nowUtc);
        var reply = Evaluate(Selling(channel: ConsentChannels.Sms) with { Purpose = ConsentPurposes.ConversationReply }, Facts("US-GA"), _nowUtc);

        // Assert
        Assert.Equal(2, marketing.Obligations.Count);
        Assert.Empty(reply.Obligations);
    }

    [Fact]
    public void APlaceNobodyKnows_RefusesMarketing_AndAPersonCanSetItAside()
    {
        // Arrange
        var nowhere = Facts().With(OutboundFact.Known(OutboundFactKeys.Location, new LocationFact()));

        // Act
        var byHand = Evaluate(Selling(), nowhere, _nowUtc);
        var dialer = Evaluate(Selling(OutboundTechnology.AutomatedDialing), nowhere, _nowUtc);
        var code = Evaluate(Selling(OutboundTechnology.BulkMessage, ConsentChannels.Sms) with { Purpose = ConsentPurposes.SecurityCode }, nowhere, _nowUtc);

        // Assert
        Assert.Equal(OutboundReasonCodes.PlaceUnknown, byHand.ReasonCode);
        Assert.True(byHand.DecidingResult.Overridable);
        Assert.False(dialer.DecidingResult.Overridable);
        Assert.True(code.IsAllowed);
    }

    [Fact]
    public void ACountryWithoutRules_RefusesAutomatedMarketingOnly()
    {
        // Arrange
        var facts = Facts().With(OutboundFact.Known(OutboundFactKeys.Location, new LocationFact { NumberCountry = "FR", Places = [new PlaceEvidence { Jurisdiction = "FR" }] }));

        // Act
        var dialer = Evaluate(Selling(OutboundTechnology.AutomatedDialing), facts, _nowUtc);
        var byHand = Evaluate(Selling(), facts, _nowUtc);

        // Assert
        Assert.Equal(OutboundReasonCodes.CountryNotCovered, dialer.ReasonCode);
        Assert.Equal(OutboundReasonCodes.Passed, byHand.ReasonCode);
    }

    [Fact]
    public void TheSitesOwnCap_IsKeptOnTopOfTheLaw()
    {
        // Arrange
        var facts = Facts("US-GA")
            .With(Site(site => site.MaximumAttempts = 1))
            .With(OutboundFact.Known(OutboundFactKeys.Attempts, new AttemptsFact { Attempts = [new AttemptFact { AtUtc = _nowUtc.AddHours(-3), Channel = ConsentChannels.Sms }] }));

        // Act
        var decision = Evaluate(Selling(), facts, _nowUtc);

        // Assert
        Assert.Equal(_nowUtc.AddHours(21), decision.NotBeforeUtc);
    }

    private static ConsentGrantFact Written()
        => new()
        {
            GrantId = "grant",
            Kind = ConsentGrantKind.ExpressWritten,
            Channel = ConsentChannels.Phone,
            Purposes = [ConsentPurposes.Marketing],
            Technologies = [nameof(OutboundTechnology.ArtificialVoice)],
            GivenUtc = _nowUtc.AddMonths(-1),
        };
}
