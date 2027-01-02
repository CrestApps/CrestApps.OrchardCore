using System.Security.Claims;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Identity;
using Moq;
using OrchardCore.Modules;
using static CrestApps.OrchardCore.Tests.OutboundRules.OutboundRulesKit;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// Tests who can set a refusal aside, which ones, and for what.
/// </summary>
public sealed class OutboundOverridesTests
{
    private const string UserId = "user-1";
    private const string Reason = "They asked me to call back tonight.";

    [Fact]
    public async Task APerson_CanSetTheirOwnRefusalAside_ForThatNumberAndThatAttemptOnly()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await CreateLateSiteAsync(cancellationToken);
        await using var node = site.CreateNode();
        var refused = (await node.Gate.AuthorizeAsync(Mine(), cancellationToken: cancellationToken)).Decision;

        // Act
        var result = await CreateOverrides(site, node).CreateAsync(Person(), refused.DecisionId, $" {Reason} ", cancellationToken);
        var otherNumber = await node.Gate.AuthorizeAsync(Mine() with { Destination = PhoneNumber.FromE164("+13055550102") }, cancellationToken: cancellationToken);
        var otherAttempt = await node.Gate.AuthorizeAsync(Mine() with { AttemptKey = "attempt-2" }, cancellationToken: cancellationToken);
        var same = await node.Gate.AuthorizeAsync(Mine(), cancellationToken: cancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Null(otherNumber.Permit);
        Assert.Null(otherAttempt.Permit);
        Assert.NotNull(same.Permit);

        // The hours of the country and of the state both refused, and each is set aside by name.
        var stored = (await node.Decisions.FindByIdAsync(refused.DecisionId, cancellationToken)).Overrides;

        Assert.Equal(["us-fl-hours", "us-hours"], stored.Select(item => item.RuleId).Order());
        Assert.All(stored, item =>
        {
            Assert.Equal((UserId, "Dana", Reason), (item.UserId, item.UserName, item.Reason));
            Assert.Equal(site.NowUtc.AddMinutes(15), item.ExpiresUtc);
            Assert.NotNull(item.UsedUtc);
        });
    }

    [Fact]
    public async Task AnOverride_EndsAfterFifteenMinutes()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await CreateLateSiteAsync(cancellationToken);
        await using var node = site.CreateNode();
        var refused = (await node.Gate.AuthorizeAsync(Mine(), cancellationToken: cancellationToken)).Decision;
        await CreateOverrides(site, node).CreateAsync(Person(), refused.DecisionId, Reason, cancellationToken);

        // Act
        site.NowUtc = site.NowUtc.AddMinutes(15);
        var late = await node.Gate.AuthorizeAsync(Mine(), cancellationToken: cancellationToken);

        // Assert
        Assert.Null(late.Permit);
    }

    [Theory]
    [InlineData("ApiToken", true, UserId)]
    [InlineData("Identity.Application", false, UserId)]
    [InlineData("Identity.Application", true, "user-2")]
    public async Task AKey_AUserWithoutThePermission_AndSomebodyElse_CannotSetARefusalAside(string authenticationType, bool isAllowed, string userId)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await CreateLateSiteAsync(cancellationToken);
        await using var node = site.CreateNode();
        var refused = (await node.Gate.AuthorizeAsync(Mine(), cancellationToken: cancellationToken)).Decision;

        // Act
        var result = await CreateOverrides(site, node, isAllowed).CreateAsync(Person(userId, authenticationType), refused.DecisionId, Reason, cancellationToken);

        // Assert
        Assert.True(result.IsForbidden);
        Assert.Empty((await node.Decisions.FindByIdAsync(refused.DecisionId, cancellationToken)).Overrides);
    }

    [Fact]
    public async Task AStop_IsFinal_AlsoWhenSomethingElseRefusesToo()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await CreateLateSiteAsync(cancellationToken);
        await using var node = site.CreateNode();
        site.Facts.With(OutboundFact.Known(OutboundFactKeys.OptOut, new OptOutFact
        {
            Stops = [new OptOutEntry { Channel = ConsentChannels.Phone }],
        }));
        var refused = (await node.Gate.AuthorizeAsync(Mine(), cancellationToken: cancellationToken)).Decision;

        // Act
        var result = await CreateOverrides(site, node).CreateAsync(Person(), refused.DecisionId, Reason, cancellationToken);

        // Assert
        Assert.Empty(refused.OverridableResults);
        Assert.False(result.Succeeded);
        Assert.Empty((await node.Decisions.FindByIdAsync(refused.DecisionId, cancellationToken)).Overrides);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public async Task AReason_IsRequired(string reason)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await CreateLateSiteAsync(cancellationToken);
        await using var node = site.CreateNode();
        var refused = (await node.Gate.AuthorizeAsync(Mine(), cancellationToken: cancellationToken)).Decision;

        // Act
        var result = await CreateOverrides(site, node).CreateAsync(Person(), refused.DecisionId, reason, cancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.False(result.IsForbidden);
    }

    [Fact]
    public async Task AnAutomatedCall_CannotBeSetAside()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await CreateLateSiteAsync(cancellationToken);
        await using var node = site.CreateNode();
        var refused = (await node.Gate.AuthorizeAsync(Mine() with { Technology = OutboundTechnology.AutomatedDialing }, cancellationToken: cancellationToken)).Decision;

        // Act
        var result = await CreateOverrides(site, node).CreateAsync(Person(), refused.DecisionId, Reason, cancellationToken);

        // Assert
        Assert.False(result.Succeeded);
    }

    private static OutboundContactRequest Mine()
        => Selling() with { ActorUserId = UserId };

    private static async Task<OutboundRulesSite> CreateLateSiteAsync(CancellationToken cancellationToken)
    {
        var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        site.NowUtc = Local("America/New_York", "2026-11-10T21:30:00");

        return site;
    }

    private static OutboundOverrides CreateOverrides(OutboundRulesSite site, OutboundRulesSite.Node node, bool isAllowed = true)
    {
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(() => site.NowUtc);

        return new OutboundOverrides(
            node.Decisions,
            new FakeAuthorizationService((permission, _) => isAllowed && permission == OutboundRulesPermissions.OverrideOutboundRules),
            clock.Object,
            new PassThroughStringLocalizer<OutboundOverrides>());
    }

    private static ClaimsPrincipal Person(string userId = UserId, string authenticationType = null)
        => new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ClaimTypes.Name, "Dana")],
            authenticationType ?? IdentityConstants.ApplicationScheme));
}
