using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.Consent.Unsubscribe;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Moq;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email;

/// <summary>
/// The email channel's own unsubscribe link, on the site's e-mail preferences page: it stops all email to the address.
/// </summary>
public sealed class EmailUnsubscribeScopeHandlerTests
{
    private readonly Mock<IEmailOptOutService> _optOut = new();

    [Fact]
    public async Task TheScope_StopsAllMarketingToo_AndHasANameForThePage()
    {
        // Arrange
        var handler = Handler();

        // Act
        var title = await handler.GetTitleAsync(EmailUnsubscribeScopeHandler.Scope, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(EmailChannelConstants.UnsubscribeScopeKind, handler.Kind);
        Assert.Equal(EmailChannelConstants.UnsubscribeScopeKind, EmailUnsubscribeScopeHandler.Scope.Kind);
        Assert.True(handler.StopsAllMarketing);
        Assert.Equal("our e-mail", title);
    }

    [Fact]
    public async Task UnsubscribeAsync_OptsTheLinksAddressOutOfEmail()
    {
        // Arrange
        var handler = Handler();
        var ticket = new UnsubscribeTicket { Address = "ann@example.com", Scope = EmailUnsubscribeScopeHandler.Scope };

        // Act
        await handler.UnsubscribeAsync(ticket, TestContext.Current.CancellationToken);

        // Assert
        _optOut.Verify(service => service.OptOutAsync("ann@example.com", It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task UnsubscribeAsync_ALinkWithNoAddress_ChangesNothing()
    {
        // Arrange
        var handler = Handler();

        // Act
        await handler.UnsubscribeAsync(new UnsubscribeTicket { Scope = EmailUnsubscribeScopeHandler.Scope }, TestContext.Current.CancellationToken);

        // Assert
        _optOut.Verify(service => service.OptOutAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task TheChannelsLink_IsASignedPreferencesLink_ReadBackToTheAddressAndThisScope()
    {
        // Arrange: the links the site's e-mail preferences page reads.
        var site = new Mock<ISite>();
        site.SetupGet(value => value.BaseUrl).Returns("https://contoso.com");
        var siteService = new Mock<ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var links = new UnsubscribeLinks(new SignedTokenService(new EphemeralDataProtectionProvider(), new TestClock(DateTime.UtcNow)), siteService.Object);

        // Act
        var url = await links.CreateUrlAsync("Ann@Example.com", EmailUnsubscribeScopeHandler.Scope, TestContext.Current.CancellationToken);
        var token = Uri.UnescapeDataString(url.AsSpan(url.IndexOf("?token=", StringComparison.Ordinal) + "?token=".Length));

        // Assert: the token is in the query string, so a long address never makes a path segment a server refuses.
        Assert.StartsWith("https://contoso.com/email-preferences?token=", url);
        Assert.True(links.TryRead(token, out var ticket));
        Assert.Equal(("ann@example.com", EmailChannelConstants.UnsubscribeScopeKind), (ticket.Address, ticket.Scope.Kind));
    }

    private EmailUnsubscribeScopeHandler Handler()
        => new(_optOut.Object, new PassThroughStringLocalizer<EmailUnsubscribeScopeHandler>());
}
