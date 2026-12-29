using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AccountingSync.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Core.Http;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Webhooks.Models;
using CrestApps.OrchardCore.Webhooks.Core.Signatures;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.RateLimits;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.AccountingSync.Endpoints;

/// <summary>
/// Receives the webhooks of the accounting packages. A webhook is taken only from the package chosen in the settings and
/// only with a signature made with the webhook key; it is stored in the provider webhook inbox, answered at once,
/// and handled after the response. Nothing in it is trusted: it only says which payments to read back from the package.
/// </summary>
internal static class AccountingWebhookEndpoint
{
    /// <summary>
    /// The HMAC-SHA256 signature in Base64 of the raw body, which both supported accounting packages send.
    /// </summary>
    public static readonly HmacWebhookSignatureValidator Sha256Base64 = new(AccountingSyncConstants.HmacSha256Base64Scheme, HashAlgorithmName.SHA256, WebhookSignatureEncoding.Base64);

    internal const int MaxBodyLength = 256 * 1024;

    /// <summary>
    /// The rate-limit group of the endpoint, held per sending address by <see cref="RateLimitsStartup"/>.
    /// </summary>
    internal const string RateLimitGroup = "accounting-sync-webhooks";

    /// <summary>
    /// The webhooks one sending address may deliver in a minute. A package sends one per batch of changed payments, so
    /// a flood of forged calls is held before the settings, secret and signature work.
    /// </summary>
    internal const int RequestsPerMinute = 300;

    public static IEndpointRouteBuilder AddAccountingWebhookEndpoint(this IEndpointRouteBuilder builder)
    {
        builder.MapPost(AccountingSyncConstants.WebhookRoutePrefix + "/{provider}", HandleAsync)
            .AllowAnonymous()
            .WithRateLimitGroup(RateLimitGroup)
            .DisableAntiforgery();

        return builder;
    }

    internal static async Task<IResult> HandleAsync(
        string provider,
        HttpContext context,
        ISiteService siteService,
        IShellHost shellHost,
        ShellSettings shellSettings,
        ILogger<AccountingWebhookInboxHandler> logger)
    {
        var services = context.RequestServices;
        var settings = await siteService.GetSettingsAsync<AccountingSyncSettings>();
        var accountingProvider = services.GetServices<IAccountingProvider>().FirstOrDefault(item => string.Equals(item.Name, provider, StringComparison.Ordinal));

        if (accountingProvider is null || !string.Equals(settings.ProviderName, accountingProvider.Name, StringComparison.Ordinal))
        {
            return TypedResults.NotFound();
        }

        var inbox = services.GetService<IProviderWebhookInbox>();

        if (inbox is null)
        {
            logger.LogError("The provider webhook inbox is not registered, so an accounting webhook could not be stored.");

            return TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var read = await RequestBodyReader.ReadAsync(context.Request, MaxBodyLength, context.RequestAborted);

        if (read.IsTooLarge)
        {
            return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        var body = read.Body ?? string.Empty;
        var key = await services.ReadSecretAsync(
            AccountingSyncConstants.WebhookKeyProtectionPurpose,
            new StoredSecret(settings.WebhookKey, settings.WebhookKeySecretName),
            logger);

        if (string.IsNullOrEmpty(key))
        {
            logger.LogWarning("Refused a webhook of {Provider}: no webhook key is set in the accounting settings, or it could not be read.", accountingProvider.Name);

            return TypedResults.Unauthorized();
        }

        var validator = services.GetServices<IWebhookSignatureValidator>().FirstOrDefault(item => string.Equals(item.Scheme, accountingProvider.WebhookSignatureScheme, StringComparison.Ordinal));

        if (validator is null || !validator.IsValid(new WebhookSignatureValidationContext
        {
            Signature = context.Request.Headers[accountingProvider.WebhookSignatureHeader].ToString(),
            Secret = key,
            SignedContent = body,
        }))
        {
            logger.LogWarning("Refused a webhook of {Provider} whose signature does not match.", accountingProvider.Name);

            return TypedResults.Unauthorized();
        }

        // A package that checks the address with a signed empty or test body gets its answer and nothing is stored.
        var changes = accountingProvider.ReadWebhook(body);

        if (changes.Count == 0)
        {
            return TypedResults.Ok();
        }

        ProviderWebhookInboxAcceptanceResult acceptance;

        try
        {
            acceptance = await inbox.AcceptAsync(
                new ProviderWebhookInboxDelivery
                {
                    ProviderName = accountingProvider.Name,
                    DeliveryId = GetDeliveryId(accountingProvider.Name, body),
                    HandlerName = AccountingSyncConstants.WebhookHandlerName,
                    Payload = JsonSerializer.Serialize(new AccountingWebhookEnvelope { Provider = accountingProvider.Name, Body = body }, JsonSerializerOptions.Web),

                    // The newest signed change time, so a replayed webhook older than the inbox's freshness window is
                    // refused.
                    OccurredUtc = changes.Max(change => change.OccurredUtc),
                },
                context.RequestAborted);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Nothing was stored: the package sends the webhook again when it gets no 200.
            logger.LogError(exception, "A webhook of {Provider} could not be stored in the provider webhook inbox.", accountingProvider.Name.SanitizeLogValue());

            return TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        if (acceptance.Status == ProviderWebhookInboxAcceptanceStatus.Duplicate)
        {
            return TypedResults.Ok();
        }

        if (acceptance.Status == ProviderWebhookInboxAcceptanceStatus.Stale)
        {
            logger.LogWarning("Refused a webhook of {Provider} whose changes are older than the inbox's freshness window.", accountingProvider.Name.SanitizeLogValue());

            return TypedResults.BadRequest();
        }

        if (acceptance.Status != ProviderWebhookInboxAcceptanceStatus.Accepted)
        {
            return TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var messageId = acceptance.MessageId;

        AfterResponseWork.Schedule(context, shellHost, shellSettings, scope => DispatchAsync(scope, messageId), logger);

        return TypedResults.Ok();
    }

    internal static string GetDeliveryId(string providerName, string body)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{providerName}\n{body}")));

    private static async Task DispatchAsync(ShellScope scope, string messageId)
    {
        try
        {
            await scope.ServiceProvider.GetRequiredService<IProviderWebhookInbox>().DispatchAsync(messageId);
        }
        catch (ConcurrencyException)
        {
            // Another node claimed the same delivery. The inbox retries it from storage.
        }
    }
}
