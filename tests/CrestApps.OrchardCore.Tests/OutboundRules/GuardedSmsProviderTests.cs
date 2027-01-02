using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Texts;
using CrestApps.OrchardCore.OutboundRules.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// Every SMS provider of a site stands behind the gate, those of other modules included: a text leaves with a permit for
/// its number, or the gate is asked on the spot.
/// </summary>
public sealed class GuardedSmsProviderTests
{
    [Fact]
    public async Task OpenAsync_WithAPermitForTheNumber_GivesTheProviderOnce()
    {
        // Arrange
        var outbound = new TestOutbound();
        var provider = new RecordingSmsProvider();
        var guarded = outbound.Guarded(provider);
        var message = Message();
        var permit = await outbound.PermitAsync(message);

        // Act
        var opened = await guarded.OpenAsync(message, permit, TestContext.Current.CancellationToken);
        var again = await Assert.ThrowsAsync<OutboundPermitException>(() => guarded.OpenAsync(message, permit, TestContext.Current.CancellationToken));

        // Assert
        Assert.Same(provider, opened);
        Assert.Equal(OutboundPermitProblem.AlreadyUsed, again.Problem);
    }

    [Fact]
    public async Task OpenAsync_WithAPermitForSomebodyElse_IsRefused()
    {
        // Arrange
        var outbound = new TestOutbound();
        var permit = await outbound.PermitAsync(Message());

        // Act
        var refusal = await Assert.ThrowsAsync<OutboundPermitException>(
            () => outbound.Guarded(new RecordingSmsProvider()).OpenAsync(Message(to: "+13055550102"), permit, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(OutboundPermitProblem.OtherDestination, refusal.Problem);
    }

    [Fact]
    public async Task OpenAsync_WithAnotherSitesPermit_IsRefused()
    {
        // Arrange
        var permit = await new TestOutbound().PermitAsync(Message());

        // Act
        var refusal = await Assert.ThrowsAsync<OutboundPermitException>(
            () => new TestOutbound().Guarded(new RecordingSmsProvider()).OpenAsync(Message(), permit, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(OutboundPermitProblem.NotFound, refusal.Problem);
    }

    [Fact]
    public async Task OpenAsync_WithAPermitThatRanOut_IsRefused()
    {
        // Arrange
        var outbound = new TestOutbound();
        var permit = await outbound.PermitAsync(Message());

        outbound.UtcNow = outbound.UtcNow.AddMinutes(1);

        // Act
        var refusal = await Assert.ThrowsAsync<OutboundPermitException>(
            () => outbound.Guarded(new RecordingSmsProvider()).OpenAsync(Message(), permit, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(OutboundPermitProblem.Expired, refusal.Problem);
    }

    [Fact]
    public async Task OpenAsync_OfAProviderNothingGuards_IsRefused()
    {
        // Arrange
        var permit = await TestOutbound.Allowing.PermitAsync(Message());

        // Act
        var refusal = await Assert.ThrowsAsync<OutboundPermitException>(
            () => new RecordingSmsProvider().OpenAsync(Message(), permit, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(OutboundPermitProblem.Unavailable, refusal.Problem);
    }

    [Fact]
    public async Task SendAsync_AsksOnceForEachText_AndKeepsWhatBecameOfIt()
    {
        // Arrange
        var outbound = new TestOutbound();
        var provider = new RecordingSmsProvider();

        // Act
        var result = await outbound.Guarded(provider).SendAsync(Message(), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Single(provider.Sent);

        var record = Assert.Single(outbound.Records);

        Assert.Equal(OrchardTextSources.Service, record.Request.SourceKey);
        Assert.Equal(ConsentPurposes.Marketing, record.Request.Purpose);
        Assert.Equal(OutboundAttemptState.Accepted, record.AttemptState);
    }

    [Fact]
    public async Task SendAsync_OfARefusedText_ReachesNoProviderAndSaysWhy()
    {
        // Arrange
        var provider = new RecordingSmsProvider();

        // Act
        var result = await TestOutbound.Refusing(OutboundReasonCodes.OptedOut).Guarded(provider).SendAsync(Message(), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty(provider.Sent);
        Assert.Contains(OutboundReasonCodes.OptedOut, Assert.Single(result.Errors).Message.Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendAsync_ToSomethingThatIsNoNumber_ReachesNoProvider()
    {
        // Arrange
        var provider = new RecordingSmsProvider();

        // Act
        var result = await new TestOutbound().Guarded(provider).SendAsync(Message(to: "not a number"), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty(provider.Sent);
    }

    [Fact]
    public async Task SendAsync_InAScopeWithAPurpose_IsJudgedByIt()
    {
        // Arrange
        var outbound = new TestOutbound();

        // Act
        using (OutboundPurposeScope.Begin(ConsentPurposes.SecurityCode, OrchardTextSources.SignIn))
        {
            await outbound.Guarded(new RecordingSmsProvider()).SendAsync(Message(), TestContext.Current.CancellationToken);
        }

        // Assert
        var record = Assert.Single(outbound.Records);

        Assert.Equal(OrchardTextSources.SignIn, record.Request.SourceKey);
        Assert.Equal(ConsentPurposes.SecurityCode, record.Request.Purpose);
    }

    [Fact]
    public async Task Resolver_GuardsTheProvidersOfOtherModules_AlsoWhenTheyChange()
    {
        // Arrange
        var outbound = new TestOutbound();
        ISmsProvider current = new RecordingSmsProvider();
        var resolver = new Mock<ISmsProviderResolver>();
        resolver.Setup(item => item.GetAsync(It.IsAny<string>())).ReturnsAsync(() => current);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped(_ => resolver.Object);
        services.AddSingleton(outbound.Guard);
        services.AddOutboundSmsGuard();
        services.AddScoped(_ => outbound.Texts);

        await using var provider = services.BuildServiceProvider();
        var guardedResolver = provider.GetRequiredService<ISmsProviderResolver>();

        // Act
        var first = await guardedResolver.GetAsync();

        current = new RecordingSmsProvider();
        var second = await guardedResolver.GetAsync();

        current = null;
        var missing = await guardedResolver.GetAsync();

        // Assert
        Assert.IsType<GuardedSmsProvider>(first);
        Assert.IsType<GuardedSmsProvider>(second);
        Assert.Null(missing);
        Assert.NotNull(provider.GetRequiredService<IOptions<OutboundSourceOptions>>().Value);
    }

    private static SmsMessage Message(string to = "+13055550101")
        => new() { From = "+12125550199", To = to, Body = "Your order is ready." };
}
