using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Endpoints;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email;

/// <summary>
/// The endpoints Microsoft Graph and Gmail push to take a notification only up to its limit, even from a caller that
/// declares no length.
/// </summary>
public sealed class EmailPushEndpointsTests
{
    [Fact]
    public async Task MicrosoftGraph_ANotificationOverTheLimit_WithoutALength_IsRefusedBeforeItIsRead()
    {
        // Arrange
        var body = new EndlessStream();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Body = body;

        // Act: nothing past the size check runs, so nothing past it is needed.
        var result = await EmailPushEndpoints.HandleGraphAsync(httpContext, notifications: null, shellHost: null, shellSettings: null);

        // Assert
        AssertRefused(result, body);
    }

    [Fact]
    public async Task Gmail_ANotificationOverTheLimit_WithoutALength_IsRefusedBeforeItIsRead()
    {
        // Arrange
        var protector = new EmailPushSourceKit.PrefixProtector();
        var body = new EndlessStream();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.QueryString = new QueryString("?key=site-key");
        httpContext.Request.Body = body;

        // Act
        var result = await EmailPushEndpoints.HandleGmailAsync(
            httpContext,
            SiteServiceFactory.Create(new EmailInboundSettings { WebhookKey = protector.Protect("site-key") }),
            protector,
            notifications: null,
            shellHost: null,
            shellSettings: null,
            logger: null);

        // Assert
        AssertRefused(result, body);
    }

    private static void AssertRefused(IResult result, EndlessStream body)
    {
        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsType<IStatusCodeHttpResult>(result, exactMatch: false).StatusCode);
        Assert.True(body.BytesProduced < EmailPushEndpoints.MaxNotificationBytes * 2);
    }
}
