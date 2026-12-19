using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using OrchardCore.Environment.Shell;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Endpoints;

/// <summary>
/// The endpoints providers push "new mail" notifications to. A notification never carries mail the site takes: it only
/// asks for a read of the address it names, once it proves it comes from the provider (Microsoft Graph's client state,
/// the site's webhook key on the Gmail push subscription). The read then fetches the mail with the address's own sign-in.
/// </summary>
internal static partial class EmailPushEndpoints
{
    /// <summary>
    /// The rate-limit group of the push endpoints, held per sending address by <see cref="EmailPushRateLimitsStartup"/>.
    /// </summary>
    internal const string RateLimitGroup = "email-push";

    /// <summary>
    /// The notifications one sending address may post in a minute: a busy mailbox fits, a flood of forged calls does not
    /// reach the key and client-state checks or ask for reads.
    /// </summary>
    internal const int RequestsPerMinute = 600;

    // A notification is a few hundred bytes; a batch of them a few kilobytes.
    private const long MaxNotificationBytes = 256 * 1024;

    // Graph's validation token is short; anything longer is not one.
    private const int MaxValidationTokenLength = 1024;

    public static IEndpointRouteBuilder AddMicrosoftGraphNotificationEndpoint(this IEndpointRouteBuilder builder)
    {
        _ = builder.MapPost(MicrosoftGraphInboundSource.NotificationsRoute, HandleGraphAsync)
            .DisableAntiforgery()
            .WithRateLimitGroup(RateLimitGroup)
            .AllowAnonymous();

        return builder;
    }

    private static async Task<IResult> HandleGraphAsync(
        HttpContext httpContext,
        MicrosoftGraphNotifications notifications,
        IShellHost shellHost,
        ShellSettings shellSettings)
    {
        // Graph checks a new subscription's address by posting a validation token it expects back as plain text.
        var validationToken = httpContext.Request.Query["validationToken"].ToString();

        if (!string.IsNullOrEmpty(validationToken))
        {
            return validationToken.Length > MaxValidationTokenLength
                ? TypedResults.BadRequest()
                : TypedResults.Text(validationToken, "text/plain");
        }

        var body = await ReadBodyAsync(httpContext);

        if (body is null)
        {
            return TypedResults.BadRequest();
        }

        var addresses = await notifications.ValidateAsync(body, httpContext.RequestAborted);

        await EmailPushReadDispatch.RequestAsync(shellHost, shellSettings, addresses);

        // Graph is answered alike whether the notification was genuine or not, so a forger learns nothing.
        return TypedResults.Accepted((string)null);
    }

    private static async Task<string> ReadBodyAsync(HttpContext httpContext)
    {
        var sizeFeature = httpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();

        if (sizeFeature is { IsReadOnly: false })
        {
            sizeFeature.MaxRequestBodySize = MaxNotificationBytes;
        }

        if (httpContext.Request.ContentLength > MaxNotificationBytes)
        {
            return null;
        }

        using var reader = new StreamReader(httpContext.Request.Body);

        try
        {
            return await reader.ReadToEndAsync(httpContext.RequestAborted);
        }
        catch (BadHttpRequestException)
        {
            return null;
        }
    }
}
