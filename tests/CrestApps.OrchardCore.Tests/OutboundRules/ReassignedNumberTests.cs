using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.ContentTransfer;
using CrestApps.OrchardCore.OutboundRules.Core.Facts;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Moq;
using OrchardCore.Modules;
using static CrestApps.OrchardCore.Tests.OutboundRules.OutboundRulesKit;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// Whether a number went to somebody else since the person agreed: which answer is used, and when the database is asked.
/// </summary>
public sealed class ReassignedNumberTests
{
    private static readonly DateOnly _agreed = new(2026, 6, 1);

    [Theory]
    [InlineData(ReassignedNumberAnswer.No, OutboundOutcome.Allowed)]
    [InlineData(ReassignedNumberAnswer.Yes, OutboundOutcome.Refused)]
    [InlineData(ReassignedNumberAnswer.NoData, OutboundOutcome.Allowed)]
    public async Task TheAnswerOfTheDatabase_DecidesAnAutomatedCall_AndIsAskedForOnce(ReassignedNumberAnswer answer, OutboundOutcome outcome)
    {
        // Arrange
        await using var site = await CreateAsync();
        var provider = Provider(answer);

        // Act
        var first = await CollectAsync(site, provider);
        await CollectAsync(site, provider);
        var decision = Evaluate(Automated(), Facts("US-FL").With(Consent()).With(first), site.NowUtc);

        // Assert
        Assert.Equal(outcome, decision.Outcome);
        provider.Verify(item => item.AskAsync(Destination, _agreed, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AnAnswerOlderThanTheRuleAllows_IsAskedForAgain()
    {
        // Arrange
        await using var site = await CreateAsync();
        var provider = Provider(ReassignedNumberAnswer.No);
        await CollectAsync(site, provider);

        // Act
        site.NowUtc = site.NowUtc.AddDays(30);
        await CollectAsync(site, provider);
        provider.Verify(item => item.AskAsync(It.IsAny<PhoneNumber>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Once);
        site.NowUtc = site.NowUtc.AddSeconds(1);
        await CollectAsync(site, provider);

        // Assert
        provider.Verify(item => item.AskAsync(It.IsAny<PhoneNumber>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task WithoutAnAccount_OrInAPreview_NothingIsAsked_AndTheAnswerIsUnknown()
    {
        // Arrange
        await using var site = await CreateAsync();
        var closed = Provider(ReassignedNumberAnswer.Yes, isAvailable: false);
        var open = Provider(ReassignedNumberAnswer.Yes);

        // Act
        var withoutAccount = await CollectAsync(site, closed);
        var preview = await CollectAsync(site, open, isPreview: true);

        // Assert
        Assert.Equal(OutboundFactState.Unknown, withoutAccount.State);
        Assert.Equal(OutboundFactState.Unknown, preview.State);
        closed.Verify(item => item.AskAsync(It.IsAny<PhoneNumber>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Never);
        open.Verify(item => item.AskAsync(It.IsAny<PhoneNumber>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("no", "2026-05-01", ReassignedNumberAnswer.No)]
    [InlineData("no", "2026-07-01", null)]
    [InlineData("yes", "2026-07-01", ReassignedNumberAnswer.Yes)]
    [InlineData("yes", "2026-05-01", null)]
    [InlineData("no data", "2026-06-01", ReassignedNumberAnswer.NoData)]
    public async Task AnImportedAnswer_IsUsedOnlyForADayItSettles(string answer, string day, ReassignedNumberAnswer? expected)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await CreateAsync();
        var clock = new Mock<IClock>();
        clock.SetupGet(item => item.UtcNow).Returns(site.NowUtc);
        var row = new ContentTransferImportRow(1, new Dictionary<string, string> { ["Phone"] = "3055550101", ["Date"] = day, ["Answer"] = answer });

        await using (var session = site.Store.CreateSession())
        {
            await new ReassignedNumbersImportTarget(new ReassignedNumberStore(session), new DefaultPhoneNumberService(), clock.Object, new PassThroughStringLocalizer<ReassignedNumbersImportTarget>())
                .ImportAsync(new ContentTransferImportBatch(new ContentTransferEntry(), [row]), cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }

        // Act
        var fact = await CollectAsync(site);

        // Assert
        Assert.False(row.Failed);
        Assert.Equal(expected, fact.As<ReassignedNumberFact>()?.Answer);
    }

    private static OutboundContactRequest Automated()
        => Selling(OutboundTechnology.AutomatedDialing);

    private static OutboundFact Consent()
        => Agreed(new ConsentGrantFact
        {
            GrantId = "grant",
            Kind = ConsentGrantKind.ExpressWritten,
            Channel = ConsentChannels.Phone,
            Purposes = [ConsentPurposes.Marketing],
            Technologies = [ConsentTechnologies.AutomatedDialing],
            GivenUtc = _agreed.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc),
        });

    private static Mock<IReassignedNumberProvider> Provider(ReassignedNumberAnswer answer, bool isAvailable = true)
    {
        var provider = new Mock<IReassignedNumberProvider>();
        provider.Setup(item => item.IsAvailableAsync(It.IsAny<CancellationToken>())).ReturnsAsync(isAvailable);
        provider.Setup(item => item.AskAsync(It.IsAny<PhoneNumber>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>())).ReturnsAsync(answer);

        return provider;
    }

    private static Task<OutboundRulesSite> CreateAsync()
        => OutboundRulesSite.CreateAsync(TestContext.Current.CancellationToken);

    private static async Task<OutboundFact> CollectAsync(OutboundRulesSite site, Mock<IReassignedNumberProvider> provider = null, bool isPreview = false)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var session = site.Store.CreateSession();

        var source = new ReassignedNumberFactSource(new ReassignedNumberStore(session), provider is null ? [] : [provider.Object]);
        var facts = await source.CollectAsync(new OutboundFactContext(Automated(), RuleSet, site.NowUtc, isPreview, (_, _) => Task.FromResult(Consent())), cancellationToken);
        await session.SaveChangesAsync(cancellationToken);

        return Assert.Single(facts);
    }
}
