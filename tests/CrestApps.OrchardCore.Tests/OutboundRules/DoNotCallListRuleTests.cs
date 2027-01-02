using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.DncRegistry;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Facts;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static CrestApps.OrchardCore.Tests.OutboundRules.OutboundRulesKit;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// What each answer of a do-not-call list does to a contact, and that each list is asked once.
/// </summary>
public sealed class DoNotCallListRuleTests
{
    private static readonly DateTime _noon = new(2026, 11, 10, 17, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(DoNotCallListState.NotListed, 0, OutboundOutcome.Allowed, OutboundReasonCodes.Passed)]
    [InlineData(DoNotCallListState.NotListed, 31, OutboundOutcome.Allowed, OutboundReasonCodes.Passed)]
    [InlineData(DoNotCallListState.NotListed, 32, OutboundOutcome.Refused, OutboundReasonCodes.RegistryCopyTooOld)]
    [InlineData(DoNotCallListState.Listed, 40, OutboundOutcome.Refused, OutboundReasonCodes.OnNationalRegistry)]
    [InlineData(DoNotCallListState.NotCovered, 0, OutboundOutcome.Refused, OutboundReasonCodes.RegistryNotCovered)]
    [InlineData(DoNotCallListState.CouldNotCheck, 0, OutboundOutcome.NotBefore, OutboundReasonCodes.EvidenceUnavailable)]
    public void TheNationalRegistry_DecidesAMarketingCall(DoNotCallListState state, int ageInDays, OutboundOutcome outcome, string reason)
    {
        // Act
        var decision = Evaluate(Selling(), Facts("US-FL").With(Lists(National(state, ageInDays))), _noon);

        // Assert
        Assert.Equal((outcome, reason), (decision.Outcome, decision.ReasonCode));
    }

    [Fact]
    public void ARegistryNobodyAsks_StopsAMachine_AndLeavesAPersonToDecide()
    {
        // Arrange
        var agreed = Agreed(Grant(ConsentGrantKind.ExpressWritten));
        var facts = Facts("US-FL").With(Lists());

        // Act
        var byHand = Evaluate(Selling(), facts, _noon);
        var byMachine = Evaluate(Selling(OutboundTechnology.AutomatedDialing), facts, _noon);
        var agreedToMachine = Evaluate(Selling(OutboundTechnology.AutomatedDialing), facts.With(agreed), _noon);

        // Assert
        Assert.Equal(OutboundOutcome.Allowed, byHand.Outcome);
        Assert.Equal(OutboundOutcome.Refused, byMachine.Outcome);
        Assert.Contains(byMachine.Results, result => result.ReasonCode == OutboundReasonCodes.RegistryNotSetUp);
        Assert.DoesNotContain(agreedToMachine.Results, result => result.ReasonCode == OutboundReasonCodes.RegistryNotSetUp);
    }

    [Theory]
    [InlineData(ConsentGrantKind.ExpressWritten, null, 0, true)]
    [InlineData(ConsentGrantKind.Express, null, 0, false)]
    [InlineData(ConsentGrantKind.Implied, ConsentBases.Purchase, 17, true)]
    [InlineData(ConsentGrantKind.Implied, ConsentBases.Purchase, 18, false)]
    [InlineData(ConsentGrantKind.Implied, ConsentBases.Inquiry, 2, true)]
    [InlineData(ConsentGrantKind.Implied, ConsentBases.Inquiry, 3, false)]
    public void AConsent_LiftsTheRegistry_ButNeverTheSitesOwnList(ConsentGrantKind kind, string basis, int monthsAgo, bool lifts)
    {
        // Arrange
        var grant = Grant(kind);
        grant.Basis = basis;
        grant.GivenUtc = _noon.AddMonths(-monthsAgo);
        var facts = Facts("US-FL").With(Agreed(grant));

        // Act
        var national = Evaluate(Selling(), facts.With(Lists(National(DoNotCallListState.Listed))), _noon);
        var own = Evaluate(Selling(), facts.With(Lists(National(DoNotCallListState.NotListed), Own(DoNotCallListState.Listed))), _noon);

        // Assert
        Assert.Equal(lifts ? OutboundOutcome.Allowed : OutboundOutcome.Refused, national.Outcome);
        Assert.Equal(OutboundReasonCodes.OnOwnList, own.ReasonCode);
    }

    [Theory]
    [InlineData(ConsentChannels.Phone, ConsentPurposes.Marketing, false)]
    [InlineData(ConsentChannels.Phone, ConsentPurposes.Informational, false)]
    [InlineData(ConsentChannels.Sms, ConsentPurposes.Marketing, false)]
    [InlineData(ConsentChannels.Sms, ConsentPurposes.Transactional, true)]
    [InlineData(ConsentChannels.Phone, ConsentPurposes.RequestedCallback, true)]
    [InlineData(ConsentChannels.Phone, ConsentPurposes.ServiceTransfer, true)]
    public void TheSitesOwnList_StopsContactsNobodyAskedFor(string channel, string purpose, bool passes)
    {
        // Arrange
        var request = Selling(channel: channel) with { Purpose = purpose };

        // Act
        var decision = Evaluate(request, Facts("US-FL").With(Lists(Own(DoNotCallListState.Listed))), _noon);

        // Assert
        Assert.Equal(passes, decision.Results.All(result => result.ReasonCode != OutboundReasonCodes.OnOwnList));
    }

    [Fact]
    public void ANumberOfAnotherCountry_IsNotOnThisCountrysRegistry()
    {
        // Arrange
        var place = OutboundFact.Known(OutboundFactKeys.Location, new LocationFact
        {
            NumberCountry = "CA",
            Places = [new PlaceEvidence { Jurisdiction = "US-FL", Evidence = PlaceEvidenceKinds.Number }],
        });

        // Act
        var decision = Evaluate(Selling(), Facts("US-FL").With(place).With(Lists()), _noon);

        // Assert
        Assert.DoesNotContain(decision.Results, result => result.RuleId == "us-registry" && result.Outcome != OutboundOutcome.Allowed);
    }

    [Fact]
    public async Task EachList_IsAskedOnce_AndANationalOneOnlyWhenItsRuleApplies()
    {
        // Arrange
        var american = Registry("us", "US", DoNotCallListState.NotListed);
        var canadian = Registry("ca", "CA", DoNotCallListState.NotListed);
        var own = Registry("own", null, DoNotCallListState.NotListed);
        var informing = Selling() with { Purpose = ConsentPurposes.Informational };

        // Act
        var selling = await CollectAsync(Selling(), american, canadian, own);
        var other = await CollectAsync(informing, american, canadian, own);

        // Assert
        Assert.Equal(["us", "own"], selling.Lists.Select(list => list.Name));
        Assert.Equal(["own"], other.Lists.Select(list => list.Name));
        Assert.All(selling.Lists, list => Assert.Equal(_noon, list.AsOfUtc));
        american.Verify(registry => registry.CheckAsync(It.IsAny<PhoneNumber>(), It.IsAny<CancellationToken>()), Times.Once);
        canadian.Verify(registry => registry.CheckAsync(It.IsAny<PhoneNumber>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AListThatFails_CouldNotBeChecked_AndTheOthersAreStillAsked()
    {
        // Arrange
        var failing = Registry("us", "US", DoNotCallListState.NotListed);
        failing.Setup(registry => registry.CheckAsync(It.IsAny<PhoneNumber>(), It.IsAny<CancellationToken>())).ThrowsAsync(new DoNotCallScreeningException("us", "no answer"));

        // Act
        var fact = await CollectAsync(Selling(), failing, Registry("own", null, DoNotCallListState.Listed));

        // Assert
        Assert.Equal([DoNotCallListState.CouldNotCheck, DoNotCallListState.Listed], fact.Lists.Select(list => list.State));
    }

    private static async Task<DoNotCallFact> CollectAsync(OutboundContactRequest request, params Mock<INationalDoNotCallRegistry>[] registries)
    {
        var source = new DoNotCallFactSource(registries.Select(registry => registry.Object), NullLogger<DoNotCallFactSource>.Instance);
        var context = new OutboundFactContext(request, RuleSet, _noon, getFactAsync: (_, _) => Task.FromResult(At(("US-FL", []))));

        return Assert.Single(await source.CollectAsync(context, TestContext.Current.CancellationToken)).As<DoNotCallFact>();
    }

    private static Mock<INationalDoNotCallRegistry> Registry(string key, string country, DoNotCallListState state)
    {
        var registry = new Mock<INationalDoNotCallRegistry>();
        registry.SetupGet(item => item.Key).Returns(key);
        registry.SetupGet(item => item.CountryCode).Returns(country);
        registry
            .Setup(item => item.CheckAsync(It.IsAny<PhoneNumber>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new DoNotCallListAnswer { Name = key, Country = country, State = state });

        return registry;
    }

    private static OutboundFact Lists(params DoNotCallListAnswer[] lists)
        => OutboundFact.Known(OutboundFactKeys.DoNotCall, new DoNotCallFact { Lists = lists });

    private static DoNotCallListAnswer National(DoNotCallListState state, int ageInDays = 0)
        => new() { Name = "registry", Country = "US", State = state, AsOfUtc = _noon.Date.AddDays(-ageInDays) };

    private static DoNotCallListAnswer Own(DoNotCallListState state)
        => new() { Name = "own", State = state, AsOfUtc = _noon };

    private static ConsentGrantFact Grant(ConsentGrantKind kind)
        => new()
        {
            GrantId = "grant",
            Kind = kind,
            Channel = ConsentChannels.Phone,
            Purposes = [ConsentPurposes.Marketing],
            Technologies = [ConsentTechnologies.AutomatedDialing],
            GivenUtc = _noon.AddDays(-1),
        };
}
