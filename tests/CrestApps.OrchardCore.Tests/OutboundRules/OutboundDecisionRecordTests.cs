using CrestApps.Core.Security;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using Microsoft.Extensions.Options;
using Moq;
using static CrestApps.OrchardCore.Tests.OutboundRules.OutboundRulesKit;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// How long decisions are kept, and what an erasure leaves of them.
/// </summary>
public sealed class OutboundDecisionRecordTests
{
    [Fact]
    public async Task AnErasure_TakesTheNumberOut_AndKeepsWhatTheRulesSaid()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        await node.Gate.DecideAsync(Selling() with { Party = new PartyRef("Contact", "contact-1") }, cancellationToken);
        await node.Gate.DecideAsync(Selling() with { AttemptKey = "other", Destination = PhoneNumbers.PhoneNumber.FromE164("+13055550102") }, cancellationToken);
        var hasher = new Mock<IKeyedHasher>();
        hasher.Setup(item => item.Hash(OutboundRulesConstants.DestinationHashPurpose, Destination.Value)).Returns("hash");
        var contributor = new OutboundDecisionPersonalDataContributor(node.Session, new DefaultPhoneNumberService(), hasher.Object, new ReassignedNumberStore(node.Session), node.CreatePreviews());
        var subject = new PersonalDataSubject(phoneNumber: Destination.Value);
        var result = new PersonalDataAnonymizeResult();

        // Act
        await contributor.AnonymizeAsync(new PersonalDataAnonymizeContext(subject, null, result), cancellationToken);
        await node.Session.SaveChangesAsync(cancellationToken);

        // Assert
        Assert.Equal(1, result.Total);
        var records = await site.ListAsync(cancellationToken);
        var erased = records.Single(record => record.AttemptKey == "attempt-1");
        Assert.Equal("hash", erased.DestinationHash);
        Assert.Null(erased.Request.Party);
        Assert.NotEmpty(erased.Results);
        Assert.DoesNotContain(Destination.Digits, System.Text.Json.JsonSerializer.Serialize(erased), StringComparison.Ordinal);
        Assert.Equal("+13055550102", records.Single(record => record.AttemptKey == "other").Request.Destination.Value);
        Assert.Equal(OutboundReasonCodes.AttemptNotFound, (await node.Gate.ConfirmAsync("attempt-1", cancellationToken: cancellationToken)).Decision.ReasonCode);
    }

    [Fact]
    public async Task Decisions_AreKeptForFiveYears_AndNeverForLessThanTwo()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        await node.Gate.DecideAsync(Selling(), cancellationToken);
        var policy = new OutboundDecisionRetentionPolicy(node.Session, Options.Create(new OutboundRulesOptions()));
        var shortPolicy = new OutboundDecisionRetentionPolicy(node.Session, Options.Create(new OutboundRulesOptions { RetentionDays = 1 }));
        var created = site.NowUtc;

        // Act
        policy.TryGetCutoff(created.AddDays(1826), out var fiveYears);
        var early = await policy.PurgeBatchAsync(fiveYears, 10, cancellationToken);
        shortPolicy.TryGetCutoff(created.AddDays(730), out var shortened);
        var stillEarly = await policy.PurgeBatchAsync(shortened, 10, cancellationToken);
        shortPolicy.TryGetCutoff(created.AddDays(732), out var due);
        var late = await policy.PurgeBatchAsync(due, 10, cancellationToken);

        // Assert
        Assert.Equal(created.AddDays(1), due);
        Assert.Equal([0, 0, 1], [early, stillEarly, late]);
    }

    [Fact]
    public void TheChannels_AreThoseOfConsent()
    {
        // Assert: a decision and a stop have to mean the same channel.
        Assert.Equal(ConsentChannels.Phone, new OutboundSource("x").Channel);
    }
}
