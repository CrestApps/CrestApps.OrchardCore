using System.Net;
using System.Security.Cryptography;
using CrestApps.Core;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.MailingLists.Mailchimp.Models;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace CrestApps.OrchardCore.MailingLists.Mailchimp.Services;

/// <summary>
/// The Mailchimp actions an admin runs on the saved settings: test the connection, list the account's audiences, add the
/// merge field a member profile field is sent to, and register a list's webhook. The settings page, the list's Mailchimp
/// card and the AI tools all run them here, so each says the same thing about the same outcome.
/// </summary>
public sealed class MailchimpAdminService
{
    private readonly IMailchimpCredentialsProvider _credentialsProvider;
    private readonly MailchimpClient _client;
    private readonly IMailingListManager _listManager;
    private readonly SiteUrlGenerator _siteUrlGenerator;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailchimpAdminService"/> class.
    /// </summary>
    /// <param name="credentialsProvider">The tenant's Mailchimp credentials.</param>
    /// <param name="client">The Mailchimp client.</param>
    /// <param name="listManager">The mailing list manager.</param>
    /// <param name="siteUrlGenerator">Builds the webhook's absolute URL from the site's base URL.</param>
    /// <param name="dataProtectionProvider">Protects the webhook's secrets.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public MailchimpAdminService(
        IMailchimpCredentialsProvider credentialsProvider,
        MailchimpClient client,
        IMailingListManager listManager,
        SiteUrlGenerator siteUrlGenerator,
        IDataProtectionProvider dataProtectionProvider,
        IClock clock,
        ILogger<MailchimpAdminService> logger)
    {
        _credentialsProvider = credentialsProvider;
        _client = client;
        _listManager = listManager;
        _siteUrlGenerator = siteUrlGenerator;
        _dataProtectionProvider = dataProtectionProvider;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Asks Mailchimp to answer with the saved settings (<c>GET /ping</c>).
    /// </summary>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>Whether Mailchimp answered, with the host that was called.</returns>
    public async Task<MailchimpAdminResult> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        var credentials = await _credentialsProvider.GetAsync(cancellationToken);

        if (credentials is null)
        {
            return MailchimpAdminResult.Of(MailchimpAdminOutcome.NotConfigured);
        }

        try
        {
            await _client.PingAsync(credentials, cancellationToken);

            return MailchimpAdminResult.Of(MailchimpAdminOutcome.Succeeded) with { Host = credentials.BaseAddress.Host };
        }
        catch (MailchimpApiException exception)
        {
            return Refused(exception) with { Host = credentials.BaseAddress.Host };
        }
        catch (Exception exception) when (IsUnreachable(exception, cancellationToken))
        {
            _logger.LogWarning(exception, "The Mailchimp connection test could not reach Mailchimp.");

            return MailchimpAdminResult.Of(MailchimpAdminOutcome.Unreachable) with { Host = credentials.BaseAddress.Host };
        }
    }

    /// <summary>
    /// Lists the audiences (lists) of the Mailchimp account, for choosing the one a mailing list is kept in.
    /// </summary>
    /// <param name="timeout">How long to wait for Mailchimp before giving up, or <see langword="null"/> for the client's own limits.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>The audiences, or why they could not be read.</returns>
    public async Task<MailchimpAdminResult> GetAudiencesAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        var credentials = await _credentialsProvider.GetAsync(cancellationToken);

        if (credentials is null)
        {
            return MailchimpAdminResult.Of(MailchimpAdminOutcome.NotConfigured);
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        if (timeout is { } wait)
        {
            limit.CancelAfter(wait);
        }

        try
        {
            var audiences = await _client.GetAudiencesAsync(credentials, limit.Token);

            return MailchimpAdminResult.Of(MailchimpAdminOutcome.Succeeded) with
            {
                Host = credentials.BaseAddress.Host,
                Audiences = audiences ?? [],
            };
        }
        catch (MailchimpApiException exception)
        {
            return Refused(exception) with { Host = credentials.BaseAddress.Host };
        }
        catch (Exception exception) when (IsUnreachable(exception, cancellationToken))
        {
            _logger.LogWarning(exception, "The Mailchimp audiences could not be read.");

            return MailchimpAdminResult.Of(MailchimpAdminOutcome.Unreachable) with { Host = credentials.BaseAddress.Host };
        }
    }

    /// <summary>
    /// Adds the merge field (a text field) a member profile field is sent to, to the list's audience, unless the audience
    /// has it already. The list's Mailchimp settings must name the merge field for the profile field.
    /// </summary>
    /// <param name="listId">The list's id.</param>
    /// <param name="field">The profile field's name.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>What happened, with the merge field's tag.</returns>
    public async Task<MailchimpAdminResult> CreateMergeFieldAsync(string listId, string field, CancellationToken cancellationToken = default)
    {
        var (problem, list, settings, credentials) = await GetListAsync(listId, cancellationToken);

        if (problem is not null)
        {
            return problem;
        }

        var tag = string.IsNullOrEmpty(field) ? null : settings.MergeFields?.GetValueOrDefault(field);

        if (!MailchimpListSettingsExtensions.IsValidMergeTag(tag))
        {
            return MailchimpAdminResult.Of(MailchimpAdminOutcome.InvalidMergeTag) with { List = list };
        }

        try
        {
            var tags = await _client.GetMergeFieldTagsAsync(credentials, settings.AudienceId, cancellationToken);

            if (tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
            {
                return MailchimpAdminResult.Of(MailchimpAdminOutcome.AlreadyDone) with { List = list, MergeTag = tag };
            }

            await _client.CreateTextMergeFieldAsync(credentials, settings.AudienceId, tag, field, cancellationToken);

            return MailchimpAdminResult.Of(MailchimpAdminOutcome.Succeeded) with { List = list, MergeTag = tag };
        }
        catch (MailchimpApiException exception)
        {
            return Refused(exception) with { List = list, MergeTag = tag };
        }
        catch (Exception exception) when (IsUnreachable(exception, cancellationToken))
        {
            _logger.LogWarning(exception, "Mailchimp could not be reached to add a merge field.");

            return MailchimpAdminResult.Of(MailchimpAdminOutcome.Unreachable) with { List = list, MergeTag = tag };
        }
    }

    /// <summary>
    /// Registers the list's webhook on its audience, at <c>mailing-lists/mailchimp/webhooks/{listId}/{secret}</c> with a
    /// new random secret, after deleting the webhook registered before. Keeps the webhook's id and its secrets, protected
    /// with the tenant's data protection keys, in the list through the list manager; the caller commits.
    /// </summary>
    /// <param name="listId">The list's id.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>What happened, with whether Mailchimp signs the webhook's requests and the host it must reach.</returns>
    public async Task<MailchimpAdminResult> RegisterWebhookAsync(string listId, CancellationToken cancellationToken = default)
    {
        var (problem, list, settings, credentials) = await GetListAsync(listId, cancellationToken);

        if (problem is not null)
        {
            return problem;
        }

        var secret = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var url = await _siteUrlGenerator.GetUrlAsync(MailchimpConstants.WebhookRouteName, new { listId = list.ItemId, secret });

        if (!Uri.TryCreate(url, UriKind.Absolute, out var webhookUrl))
        {
            return MailchimpAdminResult.Of(MailchimpAdminOutcome.NoSiteUrl) with { List = list };
        }

        try
        {
            if (!string.IsNullOrEmpty(settings.WebhookId))
            {
                await _client.DeleteWebhookAsync(credentials, settings.AudienceId, settings.WebhookId, cancellationToken);

                // The old webhook is gone at Mailchimp; forget it now, so a failed registration below leaves nothing stale.
                settings.ClearWebhook();
                list.Put(settings);
                await _listManager.UpdateAsync(list, cancellationToken: cancellationToken);
            }

            var registration = await _client.CreateWebhookAsync(credentials, settings.AudienceId, webhookUrl, cancellationToken);

            settings.WebhookId = registration.Id;
            settings.WebhookUrlSecret = _dataProtectionProvider.ProtectSetting(MailchimpConstants.WebhookSecretPurpose, secret);
            settings.WebhookSigningSecret = _dataProtectionProvider.ProtectSetting(MailchimpConstants.WebhookSecretPurpose, registration.SigningSecret);
            settings.WebhookRegisteredUtc = _clock.UtcNow;
            list.Put(settings);
            await _listManager.UpdateAsync(list, cancellationToken: cancellationToken);

            return MailchimpAdminResult.Of(MailchimpAdminOutcome.Succeeded) with
            {
                List = list,
                Host = webhookUrl.Host,
                WebhookSigned = !string.IsNullOrEmpty(registration.SigningSecret),
            };
        }
        catch (MailchimpApiException exception)
        {
            return Refused(exception) with { List = list, Host = webhookUrl.Host };
        }
        catch (Exception exception) when (IsUnreachable(exception, cancellationToken))
        {
            _logger.LogWarning(exception, "Mailchimp could not be reached to register a webhook.");

            return MailchimpAdminResult.Of(MailchimpAdminOutcome.Unreachable) with { List = list, Host = webhookUrl.Host };
        }
    }

    /// <summary>
    /// Returns whether an exception says Mailchimp could not be reached: the network failed, the resilience pipeline gave
    /// up, or the call timed out while the caller still waited.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <param name="cancellationToken">The caller's token; a cancellation it asked for is not an unreachable Mailchimp.</param>
    /// <returns><see langword="true"/> when Mailchimp could not be reached.</returns>
    public static bool IsUnreachable(Exception exception, CancellationToken cancellationToken)
        => exception is HttpRequestException or TimeoutRejectedException or BrokenCircuitException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    private async Task<(MailchimpAdminResult Problem, MailingList List, MailchimpListSettings Settings, MailchimpCredentials Credentials)> GetListAsync(string listId, CancellationToken cancellationToken)
    {
        var list = string.IsNullOrEmpty(listId) ? null : await _listManager.FindByIdAsync(listId, cancellationToken);

        if (list is null || !list.IsMailchimpList())
        {
            return (MailchimpAdminResult.Of(MailchimpAdminOutcome.NotMailchimpList) with { List = list }, null, null, null);
        }

        var settings = list.GetMailchimpSettings();

        if (string.IsNullOrWhiteSpace(settings.AudienceId))
        {
            return (MailchimpAdminResult.Of(MailchimpAdminOutcome.NoAudience) with { List = list }, null, null, null);
        }

        var credentials = await _credentialsProvider.GetAsync(cancellationToken);

        if (credentials is null)
        {
            return (MailchimpAdminResult.Of(MailchimpAdminOutcome.NotConfigured) with { List = list }, null, null, null);
        }

        return (null, list, settings, credentials);
    }

    private static MailchimpAdminResult Refused(MailchimpApiException exception)
        => MailchimpAdminResult.Of(MailchimpAdminOutcome.Refused) with
        {
            StatusCode = exception.StatusCode,
            Title = exception.Title ?? exception.StatusCode.ToString(),
            Detail = exception.Detail,
        };
}

/// <summary>
/// What a Mailchimp admin action did.
/// </summary>
public enum MailchimpAdminOutcome
{
    /// <summary>
    /// The action worked.
    /// </summary>
    Succeeded,

    /// <summary>
    /// Nothing needed doing, such as a merge field the audience already has.
    /// </summary>
    AlreadyDone,

    /// <summary>
    /// Mailchimp is not set up: no secret is named, or the secret is missing or empty.
    /// </summary>
    NotConfigured,

    /// <summary>
    /// The list does not exist or is not kept in Mailchimp.
    /// </summary>
    NotMailchimpList,

    /// <summary>
    /// The list has no Mailchimp audience yet.
    /// </summary>
    NoAudience,

    /// <summary>
    /// The list's settings name no valid merge field for the profile field.
    /// </summary>
    InvalidMergeTag,

    /// <summary>
    /// The webhook's address could not be built: the site has no base URL.
    /// </summary>
    NoSiteUrl,

    /// <summary>
    /// Mailchimp answered with an error.
    /// </summary>
    Refused,

    /// <summary>
    /// Mailchimp could not be reached.
    /// </summary>
    Unreachable,
}

/// <summary>
/// The outcome of a Mailchimp admin action, with what the page or tool says about it. It never holds the API key or a
/// webhook secret.
/// </summary>
public sealed record MailchimpAdminResult
{
    /// <summary>
    /// Gets what happened.
    /// </summary>
    public MailchimpAdminOutcome Outcome { get; init; }

    /// <summary>
    /// Gets the list the action ran on, when it was found.
    /// </summary>
    public MailingList List { get; init; }

    /// <summary>
    /// Gets the host that was called: Mailchimp's API host, or for a webhook the site's host Mailchimp must reach.
    /// </summary>
    public string Host { get; init; }

    /// <summary>
    /// Gets the status Mailchimp answered with, when it refused.
    /// </summary>
    public HttpStatusCode? StatusCode { get; init; }

    /// <summary>
    /// Gets the title of Mailchimp's error, when it refused.
    /// </summary>
    public string Title { get; init; }

    /// <summary>
    /// Gets the detail of Mailchimp's error, without e-mail addresses, when it gave one.
    /// </summary>
    public string Detail { get; init; }

    /// <summary>
    /// Gets the merge field's tag, for a merge field action.
    /// </summary>
    public string MergeTag { get; init; }

    /// <summary>
    /// Gets whether Mailchimp signs the registered webhook's requests.
    /// </summary>
    public bool WebhookSigned { get; init; }

    /// <summary>
    /// Gets the account's audiences, when they were listed.
    /// </summary>
    public IReadOnlyList<MailchimpAudience> Audiences { get; init; } = [];

    /// <summary>
    /// Gets whether the action worked or had nothing to do.
    /// </summary>
    public bool Succeeded
        => Outcome is MailchimpAdminOutcome.Succeeded or MailchimpAdminOutcome.AlreadyDone;

    /// <summary>
    /// Returns a result with the given outcome.
    /// </summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>The result.</returns>
    public static MailchimpAdminResult Of(MailchimpAdminOutcome outcome)
        => new() { Outcome = outcome };
}
