using System.ComponentModel.DataAnnotations;
using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;

/// <summary>
/// Refuses an email address whose settings cannot work: one that sends through its own SMTP server without a server,
/// reads its mailbox without an IMAP server, moves received mail without naming the folder, limits received mail
/// outside the allowed range, signs in with an unknown provider or without an app registration, or is told of new
/// Gmail through a topic that isn't a full Pub/Sub topic name. It runs whether the address is saved from the editor or
/// imported by a recipe, so both are held to the same rules.
/// </summary>
public sealed class EmailAddressSettingsRule : IChannelEndpointRule
{
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailAddressSettingsRule"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EmailAddressSettingsRule(IStringLocalizer<EmailAddressSettingsRule> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task ValidateAsync(ValidatingContext<OmnichannelChannelEndpoint> context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var endpoint = context.Model;

        if (endpoint is null || !endpoint.TryGet<EmailAddressSettings>(out var settings))
        {
            return Task.CompletedTask;
        }

        var usedForEmail = endpoint.HasCapability(OmnichannelConstants.Channels.Email);

        // The editor shows the received-mail limit, the sign-in and Gmail's topic on every email address, so they are
        // checked on every email address.
        if (usedForEmail || string.Equals(endpoint.GetAddressType(), OmnichannelAddressTypes.EmailAddress, StringComparison.OrdinalIgnoreCase))
        {
            ValidateInbound(settings, context);
        }

        // The other settings only matter while the address is used for email; an address that is not is never sent from.
        if (!usedForEmail)
        {
            return Task.CompletedTask;
        }

        if (string.Equals(settings.TransportName, EmailChannelConstants.Transports.Smtp, StringComparison.OrdinalIgnoreCase) &&
            settings.Smtp?.IsConfigured != true)
        {
            context.Result.Fail(new ValidationResult(S["Enter the SMTP server the address sends through."], ["SmtpHost"]));
        }

        if (settings.InboundMode == EmailInboundMode.Mailbox)
        {
            if (settings.Mailbox?.Server?.IsConfigured != true)
            {
                context.Result.Fail(new ValidationResult(S["Enter the IMAP server the address's mailbox is read from."], ["ImapHost"]));
            }

            if (settings.Mailbox?.AfterProcessing == EmailMailboxAfterProcessing.MoveToFolder &&
                string.IsNullOrWhiteSpace(settings.Mailbox.ProcessedFolder))
            {
                context.Result.Fail(new ValidationResult(S["Enter the folder received email is moved to."], ["ProcessedFolder"]));
            }

            // Matched against the first word of the host's Authentication-Results header, so anything that is not one
            // word would never match and no sender's domain would ever count as authenticated.
            if (settings.Mailbox?.TrustedAuthenticationServerId is { Length: > 0 } serverId &&
                serverId.Any(character => char.IsWhiteSpace(character) || character is ';' or '=' or '(' or ')'))
            {
                context.Result.Fail(new ValidationResult(S["Enter only the server name, such as mx.google.com: the first word of the mail host's Authentication-Results header."], ["TrustedAuthenticationServerId"]));
            }
        }

        ValidateSignInServers(settings, context);

        var limits = settings.Limits;

        if (limits is not null)
        {
            if (limits.MaxPerHour < 0 || limits.MaxPerDay < 0 || limits.MaxPerHourPerDomain < 0 || limits.MinimumSecondsBetweenSends < 0)
            {
                context.Result.Fail(new ValidationResult(S["Sending limits cannot be negative. Use 0 for no limit."], ["MaxPerHour"]));
            }

            if (limits.MaxPerHour > 0 && limits.MaxPerDay > 0 && limits.MaxPerHour > limits.MaxPerDay)
            {
                context.Result.Fail(new ValidationResult(S["The hourly limit cannot be above the daily limit."], ["MaxPerHour"]));
            }

            if (limits.WarmUp && limits.WarmUpFirstDayLimit < 1)
            {
                context.Result.Fail(new ValidationResult(S["Enter how many emails the address may send on the first day of its warm-up."], ["WarmUpFirstDayLimit"]));
            }
        }

        return Task.CompletedTask;
    }

    // The provider's sign-in only works at the provider's own mail servers, and is never sent to another.
    private void ValidateSignInServers(EmailAddressSettings settings, ValidatingContext<OmnichannelChannelEndpoint> context)
    {
        if (settings.OAuth is not { IsConfigured: true } connection || EmailOAuthProviders.GetMailHosts(connection.Provider) is not { Count: > 1 } hosts)
        {
            return;
        }

        if (connection.UseForSmtp &&
            string.Equals(settings.TransportName, EmailChannelConstants.Transports.Smtp, StringComparison.OrdinalIgnoreCase) &&
            settings.Smtp is { IsConfigured: true } smtp &&
            !EmailOAuthProviders.IsMailHost(connection.Provider, smtp.Host))
        {
            context.Result.Fail(new ValidationResult(S["The address signs in with its provider, so it can only send through the provider's own server, {0}. Enter that server, or sign in to this one with a password.", hosts[1]], ["SmtpHost"]));
        }

        if (connection.UseForImap &&
            settings.InboundMode == EmailInboundMode.Mailbox &&
            settings.Mailbox?.Server is { IsConfigured: true } imap &&
            !EmailOAuthProviders.IsMailHost(connection.Provider, imap.Host))
        {
            context.Result.Fail(new ValidationResult(S["The address signs in with its provider, so its mailbox can only be read from the provider's own server, {0}. Enter that server, or sign in to this one with a password.", hosts[0]], ["ImapHost"]));
        }
    }

    private void ValidateInbound(EmailAddressSettings settings, ValidatingContext<OmnichannelChannelEndpoint> context)
    {
        if (settings.InboundThrottle is { } throttle)
        {
            if (throttle.MaxMessages < 0 || throttle.MaxMessages > EmailInboundThrottleSettings.MaxAllowed)
            {
                context.Result.Fail(new ValidationResult(S["Allow between 0 and {0} emails; 0 turns the limit off.", EmailInboundThrottleSettings.MaxAllowed], ["MaxMessages"]));
            }

            // The window only counts while the limit is on.
            if (throttle.MaxMessages > 0 && (throttle.WindowMinutes < 1 || throttle.WindowMinutes > EmailInboundThrottleSettings.MaxWindowMinutes))
            {
                context.Result.Fail(new ValidationResult(S["The window is between 1 and {0} minutes.", EmailInboundThrottleSettings.MaxWindowMinutes], ["WindowMinutes"]));
            }
        }

        if (settings.OAuth?.Provider is { Length: > 0 } provider)
        {
            if (provider is not EmailOAuthProviders.Microsoft and not EmailOAuthProviders.Google)
            {
                context.Result.Fail(new ValidationResult(S["Choose Microsoft 365 or Google."], ["Provider"]));
            }

            if (string.IsNullOrWhiteSpace(settings.OAuth.ConnectionId))
            {
                context.Result.Fail(new ValidationResult(S["Choose the app registration the address signs in with."], ["ConnectionId"]));
            }
        }

        if (settings.InboundMode == EmailInboundMode.Gmail &&
            (settings.Gmail?.TopicName is not { } topic ||
            !topic.StartsWith("projects/", StringComparison.Ordinal) ||
            !topic.Contains("/topics/", StringComparison.Ordinal)))
        {
            context.Result.Fail(new ValidationResult(S["Enter the full name of the Pub/Sub topic, such as projects/my-project/topics/support-inbox."], ["GmailTopicName"]));
        }
    }
}
