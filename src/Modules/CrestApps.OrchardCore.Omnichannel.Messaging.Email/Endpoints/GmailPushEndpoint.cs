using CrestApps.OrchardCore.Core.Http;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell;
using OrchardCore.RateLimits;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Endpoints;

/// <summary>
/// The Gmail push endpoint, <c>POST api/omnichannel/email/gmail/push?key=…</c>, which the Pub/Sub push subscription of the
/// mailbox's watch posts to. The call must carry the site's inbound webhook key; the message only names the mailbox,
/// whose new mail is then read from Gmail with the address's own sign-in.
/// </summary>
internal static partial class EmailPushEndpoints
{
    public static IEndpointRouteBuilder AddGmailPushEndpoint(this IEndpointRouteBuilder builder)
    {
        _ = builder.MapPost(GmailInboundSource.PushRoute, HandleGmailAsync)
            .DisableAntiforgery()
            .WithRateLimitGroup(RateLimitGroup)
            .AllowAnonymous();

        return builder;
    }

    internal static async Task<IResult> HandleGmailAsync(
        HttpContext httpContext,
        ISiteService siteService,
        IEmailSecretProtector secretProtector,
        GmailPushNotifications notifications,
        IShellHost shellHost,
        ShellSettings shellSettings,
        ILogger<GmailPushNotifications> logger)
    {
        var settings = await siteService.GetSettingsAsync<EmailInboundSettings>();
        var keyMatches = EmailWebhookKey.Check(httpContext.Request, settings, secretProtector);

        // Without a key the endpoint is not set up on this tenant, and it answers as if it did not exist.
        if (keyMatches is null)
        {
            return TypedResults.NotFound();
        }

        if (keyMatches == false)
        {
            logger.LogWarning("A Gmail push notification carried a wrong or missing key and was refused.");

            return TypedResults.Unauthorized();
        }

        var read = await RequestBodyReader.ReadAsync(httpContext.Request, MaxNotificationBytes, httpContext.RequestAborted);

        if (read.IsTooLarge)
        {
            return TypedResults.BadRequest();
        }

        var addresses = await notifications.ValidateAsync(read.Body, httpContext.RequestAborted);

        await EmailPushReadDispatch.RequestAsync(shellHost, shellSettings, addresses);

        // Pub/Sub takes any success as delivered, so a notice about a mailbox no address reads is not sent again.
        return TypedResults.NoContent();
    }
}
