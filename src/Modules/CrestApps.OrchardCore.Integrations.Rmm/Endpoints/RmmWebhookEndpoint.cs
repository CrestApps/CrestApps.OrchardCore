using System.Text;
using CrestApps.OrchardCore.Core.Http;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Webhooks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.RateLimits;
using YesSql;

namespace CrestApps.OrchardCore.Integrations.Rmm.Endpoints;

/// <summary>
/// Receives an RMM tool's webhooks at <c>/rmm/webhooks/{connectionId}</c>. A webhook is checked (the provider's
/// signature or key, against the connection's webhook secret), stored in the provider webhook inbox, and acted on after
/// the answer is sent.
/// </summary>
internal static class RmmWebhookEndpoint
{
    /// <summary>The largest body accepted.</summary>
    internal const int MaxBodyLength = 256 * 1024;

    /// <summary>
    /// The rate-limit group of the endpoint, held per sending address by <see cref="RateLimitsStartup"/>.
    /// </summary>
    internal const string RateLimitGroup = "rmm-webhooks";

    /// <summary>
    /// The webhooks one sending address may deliver in a minute: an alert storm fits, a flood of forged calls does not
    /// reach the connection lookup and the signature check.
    /// </summary>
    internal const int RequestsPerMinute = 1200;

    public static IEndpointRouteBuilder AddRmmWebhookEndpoint(this IEndpointRouteBuilder builder)
    {
        builder.MapPost(RmmConstants.WebhookPath, HandleAsync)
            .AllowAnonymous()
            .WithName(RmmConstants.WebhookRouteName)
            .WithRateLimitGroup(RateLimitGroup)
            .DisableAntiforgery();

        return builder;
    }

    internal static async Task<IResult> HandleAsync(
        string connectionId,
        HttpContext context,
        RmmWebhookReceiver receiver,
        IShellHost shellHost,
        ShellSettings shellSettings,
        ILogger<RmmWebhookReceiver> logger)
    {
        if (context.Request.ContentLength > MaxBodyLength)
        {
            return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        var body = await ReadBodyAsync(context.Request, context.RequestAborted);

        if (body is null)
        {
            return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        var receipt = await receiver.ReceiveAsync(connectionId, name => context.Request.Headers[name].ToString(), body, context.RequestAborted);

        switch (receipt.Status)
        {
            case RmmWebhookReceiptStatus.NotFound:
                return TypedResults.NotFound();
            case RmmWebhookReceiptStatus.Unauthorized:
                return TypedResults.Unauthorized();
            case RmmWebhookReceiptStatus.Unavailable:
                return TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
            case RmmWebhookReceiptStatus.Duplicate:
                return TypedResults.Ok();
            case RmmWebhookReceiptStatus.Stale:
                return TypedResults.BadRequest();
        }

        var messageId = receipt.MessageId;

        AfterResponseWork.Schedule(context, shellHost, shellSettings, scope => DispatchAsync(scope, messageId), logger);

        return TypedResults.Ok();
    }

    private static async Task DispatchAsync(ShellScope scope, string messageId)
    {
        var inbox = scope.ServiceProvider.GetRequiredService<IProviderWebhookInbox>();

        try
        {
            await inbox.DispatchAsync(messageId);
        }
        catch (ConcurrencyException)
        {
            // Another node claimed the same delivery. The inbox retries it from storage.
        }
    }

    private static async Task<string> ReadBodyAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;

        while ((read = await request.Body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxBodyLength)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
