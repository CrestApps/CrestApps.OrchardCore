using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Facts;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Tests.Consent;
using static CrestApps.OrchardCore.Tests.OutboundRules.OutboundRulesKit;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// The consents on record as the rules see them, from the record to the answer.
/// </summary>
public sealed class ConsentFactTests
{
    private const OutboundTechnology AICall = OutboundTechnology.AutomatedDialing | OutboundTechnology.ArtificialVoice | OutboundTechnology.AIConversation;

    private static readonly DateTime _noon = new(2026, 11, 10, 17, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task AWrittenConsentThatNamesAnAIVoice_LetsTheAICall_AndOneWithoutDoesNot()
    {
        // Arrange
        await using var site = await ConsentGrantSite.CreateAsync(TestContext.Current.CancellationToken);

        // Act
        var before = await EvaluateAsync(site, Selling(AICall));
        await site.UseAsync(grants => grants.RecordAsync(DefaultConsentGrantServiceTests.Written(request => request.Technologies = [ConsentTechnologies.AutomatedDialing])));
        var withoutVoice = await EvaluateAsync(site, Selling(AICall));
        await site.UseAsync(grants => grants.RecordAsync(DefaultConsentGrantServiceTests.Written(request => request.Wording = "An AI may call me.")));
        var with = await EvaluateAsync(site, Selling(AICall));

        // Assert
        Assert.Equal((OutboundOutcome.Refused, OutboundReasonCodes.ConsentMissing), (before.Outcome, before.ReasonCode));
        Assert.Equal((OutboundOutcome.Refused, OutboundReasonCodes.ConsentLacksTechnology), (withoutVoice.Outcome, withoutVoice.ReasonCode));
        Assert.Equal(OutboundOutcome.Allowed, with.Outcome);
    }

    [Theory]
    [InlineData("text", OutboundReasonCodes.ConsentForAnotherChannel)]
    [InlineData("seller", OutboundReasonCodes.ConsentForAnotherSeller)]
    [InlineData("ended", OutboundReasonCodes.ConsentEnded)]
    [InlineData("purpose", OutboundReasonCodes.ConsentForAnotherPurpose)]
    [InlineData("word", OutboundReasonCodes.ConsentTooWeak)]
    public async Task AConsentForSomethingElse_DoesNotServe_AndTheAnswerSaysWhy(string kind, string reason)
    {
        // Arrange
        await using var site = await ConsentGrantSite.CreateAsync(TestContext.Current.CancellationToken);
        await site.UseAsync(grants => grants.RecordAsync(DefaultConsentGrantServiceTests.Written(request =>
        {
            switch (kind)
            {
                case "text": request.Channel = ConsentChannels.Sms; break;
                case "seller": request.Seller = "Contoso"; break;
                case "ended": request.EndsUtc = _noon; break;
                case "purpose": request.Purposes = [ConsentPurposes.Transactional]; break;
                default: request.Kind = ConsentGrantKind.Express; break;
            }
        })));

        // Act
        var decision = await EvaluateAsync(site, Selling(AICall));

        // Assert
        Assert.Equal((OutboundOutcome.Refused, reason), (decision.Outcome, decision.ReasonCode));
    }

    [Fact]
    public async Task AConsentWhoseWordingWasChanged_ProvesNothing()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await ConsentGrantSite.CreateAsync(cancellationToken);
        var id = (await site.UseAsync(grants => grants.RecordAsync(DefaultConsentGrantServiceTests.Written(request => request.Wording = "You may text me.")))).Grant.ItemId;

        await using (var session = site.Store.CreateSession())
        {
            var grant = await site.CreateService(session).GetAsync(id, cancellationToken);
            grant.Evidence.Text = "An AI may call me.";
            await session.SaveAsync(grant, cancellationToken: cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }

        // Act
        var decision = await EvaluateAsync(site, Selling(AICall));

        // Assert
        Assert.Equal(OutboundReasonCodes.ConsentMissing, decision.ReasonCode);
    }

    [Theory]
    [InlineData("+13055550101", ConsentChannels.Phone, ConsentBases.Purchase, 18)]
    [InlineData("+13055550101", ConsentChannels.Phone, ConsentBases.Inquiry, 3)]
    [InlineData("+14165550101", ConsentChannels.Sms, ConsentBases.Purchase, 24)]
    [InlineData("+14165550101", ConsentChannels.Sms, ConsentBases.Inquiry, 6)]
    public async Task AnImpliedConsent_LastsAsLongAsTheRuleDataSays(string number, string channel, string basis, int months)
    {
        // Arrange
        var source = new OutboundConsentTermSource(new EmbeddedOutboundRuleSetProvider(), new DefaultPhoneNumberPlaceService(new DefaultPhoneNumberService()));
        var given = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        var request = DefaultConsentGrantServiceTests.Implied(given, basis);
        request.Address = number;
        request.Channel = channel;

        // Act
        var end = await source.GetEndAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(given.AddMonths(months), end);
    }

    private static async Task<OutboundDecision> EvaluateAsync(ConsentGrantSite site, OutboundContactRequest request)
    {
        var facts = await site.UseAsync(grants => new ConsentGrantsFactSource(grants).CollectAsync(new OutboundFactContext(request, RuleSet, _noon)));

        return Evaluate(request, Facts("US-FL").With(Assert.Single(facts)), _noon);
    }
}
