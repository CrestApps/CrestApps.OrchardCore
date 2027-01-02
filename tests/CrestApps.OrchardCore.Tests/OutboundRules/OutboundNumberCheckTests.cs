using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using static CrestApps.OrchardCore.Tests.OutboundRules.OutboundRulesKit;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// Tests the answer about one number: whether it can be contacted now, and when it can first.
/// </summary>
public sealed class OutboundNumberCheckTests
{
    [Theory]
    [InlineData("US-FL", "America/New_York", "2026-11-11T09:00", "eight in the part of Florida on Central time")]
    [InlineData("US-TX", "America/Chicago", "2026-11-11T10:00", "nine in the part of Texas on Mountain time")]
    public async Task ANumber_AtNight_SaysWhenItCanFirstBeCalled_AndKeepsNothing(string place, string timeZoneId, string first, string because)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await CreateSiteAsync(place, timeZoneId, "2026-11-10T22:30", cancellationToken);
        await using var node = site.CreateNode();

        // Act
        var result = await new OutboundNumberCheck(node.Gate).CheckAsync(Call(), cancellationToken);

        // Assert
        Assert.Equal(OutboundOutcome.NotBefore, result.Decision.Outcome);
        Assert.True(result.FirstAllowedUtc == Local(timeZoneId, first), $"{because}: {result.FirstAllowedUtc:O}");
        Assert.Contains(result.Decision.Facts, fact => fact.Key == OutboundFactKeys.Location);
        Assert.Empty(await site.ListAsync(cancellationToken));
    }

    [Fact]
    public async Task ANumber_ThatCanBeCalled_SaysSo()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await CreateSiteAsync("US-FL", "America/New_York", "2026-11-10T12:00", cancellationToken);
        await using var node = site.CreateNode();

        // Act
        var result = await new OutboundNumberCheck(node.Gate).CheckAsync(Call(), cancellationToken);

        // Assert
        Assert.True(result.Decision.IsAllowed);
        Assert.Equal(result.Decision.DecidedUtc, result.FirstAllowedUtc);
    }

    [Fact]
    public async Task APersonWhoStopped_HasNoFirstTime()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await CreateSiteAsync("US-FL", "America/New_York", "2026-11-10T22:30", cancellationToken);
        site.Facts.With(OutboundFact.Known(
            OutboundFactKeys.OptOut,
            new OptOutFact { Stops = [new OptOutEntry { Channel = ConsentChannels.Phone }] }));
        await using var node = site.CreateNode();

        // Act
        var result = await new OutboundNumberCheck(node.Gate).CheckAsync(Call(), cancellationToken);

        // Assert
        Assert.Equal(OutboundOutcome.Refused, result.Decision.Outcome);
        Assert.Null(result.FirstAllowedUtc);
    }

    private static OutboundNumberCheckRequest Call()
        => new()
        {
            Number = Destination,
            CallerId = OwnNumber,
            Channel = ConsentChannels.Phone,
            Purpose = ConsentPurposes.Marketing,
            Technology = OutboundTechnology.HumanDialed,
        };

    private static async Task<OutboundRulesSite> CreateSiteAsync(string place, string timeZoneId, string localTime, CancellationToken cancellationToken)
    {
        var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        site.Sources.Add(OutboundNumberCheck.CallSourceKey, source => source.Technology = OutboundTechnology.HumanDialed);
        site.Facts = Facts(place);
        site.NowUtc = Local(timeZoneId, localTime);

        return site;
    }
}
