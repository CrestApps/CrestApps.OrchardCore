using CrestApps.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Deliverability;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Transports;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;

/// <summary>
/// Reads and saves an e-mail address's settings as the address editor's E-mail card does: sender, transport or
/// provider, SMTP and IMAP servers (a password left empty keeps the stored one, but only while the server, port,
/// security and user name stay the ones it was saved with), default subject, signature, unsubscribe link, inbound mode
/// and mailbox folders, and the sending limits with their warm-up. A change of limits, or resuming bulk sending, gives
/// the mail held back new turns once the address is saved. The card and the e-mail AI tools apply them here.
/// </summary>
internal sealed class EmailAddressSettingsEditor
{
    private readonly IEmailSecretProtector _secretProtector;
    private readonly IEmailSendingGovernor _governor;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailAddressSettingsEditor"/> class.
    /// </summary>
    /// <param name="secretProtector">Protects the stored passwords.</param>
    /// <param name="governor">The sending governor.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EmailAddressSettingsEditor(
        IEmailSecretProtector secretProtector,
        IEmailSendingGovernor governor,
        IClock clock,
        IStringLocalizer<EmailAddressSettingsEditor> stringLocalizer)
    {
        _secretProtector = secretProtector;
        _governor = governor;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Fills the card's values from the address's stored settings; passwords are never read back, only whether one is stored.
    /// </summary>
    /// <param name="model">The card's view model.</param>
    /// <param name="endpoint">The address.</param>
    public static void Populate(EmailAddressSettingsViewModel model, OmnichannelChannelEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(endpoint);

        var settings = endpoint.TryGet<EmailAddressSettings>(out var stored) ? stored : new EmailAddressSettings();
        var smtp = settings.Smtp ?? new EmailServerSettings();
        var mailbox = settings.Mailbox ?? new EmailMailboxSettings();
        var imap = mailbox.Server ?? new EmailServerSettings();
        var limits = settings.Limits ?? new EmailSendingLimits();

        model.AddressId = endpoint.ItemId;
        model.SenderName = settings.SenderName;
        model.TransportName = string.IsNullOrEmpty(settings.TransportName) ? EmailChannelConstants.Transports.OrchardCore : settings.TransportName;
        model.ProviderName = settings.ProviderName;
        model.SmtpHost = smtp.Host;
        model.SmtpPort = smtp.Port;
        model.SmtpSecurity = smtp.Security;
        model.SmtpUserName = smtp.UserName;
        model.HasSmtpPassword = !string.IsNullOrEmpty(smtp.Password);
        model.DefaultSubject = settings.DefaultSubject;
        model.Signature = settings.Signature;
        model.IncludeUnsubscribeLink = settings.IncludeUnsubscribeLink;
        model.InboundMode = settings.InboundMode;
        model.ImapHost = imap.Host;
        model.ImapPort = imap.Port;
        model.ImapSecurity = imap.Security;
        model.ImapUserName = imap.UserName;
        model.HasImapPassword = !string.IsNullOrEmpty(imap.Password);
        model.MailboxFolder = string.IsNullOrWhiteSpace(mailbox.Folder) ? EmailMailboxSettings.DefaultFolder : mailbox.Folder;
        model.AfterProcessing = mailbox.AfterProcessing;
        model.ProcessedFolder = mailbox.ProcessedFolder;
        model.InitialLookbackDays = mailbox.InitialLookbackDays;
        model.TrustedAuthenticationServerId = mailbox.TrustedAuthenticationServerId;
        model.MaxPerHour = limits.MaxPerHour;
        model.MaxPerDay = limits.MaxPerDay;
        model.MaxPerHourPerDomain = limits.MaxPerHourPerDomain;
        model.MinimumSecondsBetweenSends = limits.MinimumSecondsBetweenSends;
        model.WarmUp = limits.WarmUp;
        model.WarmUpFirstDayLimit = limits.WarmUpFirstDayLimit;
        model.WarmUpStartedUtc = limits.WarmUpStartedUtc;
        model.PauseOnPoorHealth = limits.PauseOnPoorHealth;
    }

    /// <summary>
    /// Applies the card's values to the address. Whether the settings can work is checked by
    /// <see cref="EmailAddressSettingsRule"/> when the address is saved.
    /// </summary>
    /// <param name="endpoint">The e-mail address.</param>
    /// <param name="model">The card's values.</param>
    /// <param name="isSaved">Tells, once every editor has run, whether the address is saved, so held mail gets new turns only then.</param>
    /// <returns>The refused fields, by the card's field names: a password that must be typed again.</returns>
    public async Task<IReadOnlyList<(string Field, LocalizedString Message)>> ApplyAsync(
        OmnichannelChannelEndpoint endpoint,
        EmailAddressSettingsViewModel model,
        Func<bool> isSaved)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(model);

        var errors = new List<(string, LocalizedString)>();
        var settings = endpoint.TryGet<EmailAddressSettings>(out var stored) ? stored : new EmailAddressSettings();

        settings.SenderName = model.SenderName?.Trim();
        settings.TransportName = model.TransportName?.Trim();
        settings.ProviderName = model.ProviderName?.Trim();
        settings.DefaultSubject = model.DefaultSubject?.Trim();
        settings.Signature = model.Signature?.Trim();
        settings.IncludeUnsubscribeLink = model.IncludeUnsubscribeLink;
        settings.InboundMode = model.InboundMode;

        settings.Smtp = Update(
            settings.Smtp,
            model.SmtpHost,
            model.SmtpPort,
            model.SmtpSecurity,
            model.SmtpUserName,
            model.SmtpPassword,
            EmailServerConnection.SmtpSubmissionPort,
            EmailServerConnection.SmtpImplicitTlsPort,
            out var smtpPasswordDropped);

        // A dropped password is asked for again only where the address uses it, so the person knows to type it; a
        // server the address does not use simply loses it.
        if (smtpPasswordDropped && string.Equals(settings.TransportName, EmailChannelConstants.Transports.Smtp, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add((nameof(model.SmtpPassword), S["Type the SMTP password again. A stored password is only kept for the server, port, security and user name it was saved with."]));
        }

        settings.Mailbox ??= new EmailMailboxSettings();
        settings.Mailbox.Server = Update(
            settings.Mailbox.Server,
            model.ImapHost,
            model.ImapPort,
            model.ImapSecurity,
            model.ImapUserName,
            model.ImapPassword,
            EmailServerConnection.ImapPort,
            EmailServerConnection.ImapImplicitTlsPort,
            out var imapPasswordDropped);

        if (imapPasswordDropped && settings.InboundMode == EmailInboundMode.Mailbox)
        {
            errors.Add((nameof(model.ImapPassword), S["Type the IMAP password again. A stored password is only kept for the server, port, security and user name it was saved with."]));
        }

        settings.Mailbox.Folder = string.IsNullOrWhiteSpace(model.MailboxFolder) ? EmailMailboxSettings.DefaultFolder : model.MailboxFolder.Trim();
        settings.Mailbox.AfterProcessing = model.AfterProcessing;
        settings.Mailbox.ProcessedFolder = model.ProcessedFolder?.Trim();
        settings.Mailbox.InitialLookbackDays = Math.Clamp(model.InitialLookbackDays, 0, 30);
        settings.Mailbox.TrustedAuthenticationServerId = string.IsNullOrWhiteSpace(model.TrustedAuthenticationServerId) ? null : model.TrustedAuthenticationServerId.Trim();

        settings.Limits ??= new EmailSendingLimits();

        var limitsChanged =
            settings.Limits.MaxPerHour != model.MaxPerHour ||
            settings.Limits.MaxPerDay != model.MaxPerDay ||
            settings.Limits.MaxPerHourPerDomain != model.MaxPerHourPerDomain ||
            settings.Limits.MinimumSecondsBetweenSends != model.MinimumSecondsBetweenSends ||
            settings.Limits.WarmUp != model.WarmUp ||
            settings.Limits.WarmUpFirstDayLimit != model.WarmUpFirstDayLimit;

        settings.Limits.MaxPerHour = model.MaxPerHour;
        settings.Limits.MaxPerDay = model.MaxPerDay;
        settings.Limits.MaxPerHourPerDomain = model.MaxPerHourPerDomain;
        settings.Limits.MinimumSecondsBetweenSends = model.MinimumSecondsBetweenSends;
        settings.Limits.WarmUpFirstDayLimit = model.WarmUpFirstDayLimit;
        settings.Limits.PauseOnPoorHealth = model.PauseOnPoorHealth;

        // The warm-up counts its days from when it was turned on; turning it off and on again starts it over. One
        // turned on without a date (by a recipe or an import) is dated on this save, so it starts to ramp at last.
        if (model.WarmUp && (!settings.Limits.WarmUp || settings.Limits.WarmUpStartedUtc is null))
        {
            settings.Limits.WarmUpStartedUtc = _clock.UtcNow;
        }
        else if (!model.WarmUp)
        {
            settings.Limits.WarmUpStartedUtc = null;
        }

        settings.Limits.WarmUp = model.WarmUp;

        if (model.ResumeBulkSending && !string.IsNullOrEmpty(endpoint.ItemId))
        {
            await _governor.ResumeAsync(endpoint.ItemId);
        }

        if (limitsChanged || model.ResumeBulkSending)
        {
            GiveHeldMailNewTurns(endpoint, isSaved);
        }

        endpoint.Put(settings);

        return errors;
    }

    /// <summary>
    /// Resumes bulk sending from an address that was paused for poor health, as the card's Resume Bulk Sending box does.
    /// </summary>
    /// <param name="endpoint">The e-mail address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task ResumeBulkSendingAsync(OmnichannelChannelEndpoint endpoint, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        await _governor.ResumeAsync(endpoint.ItemId, cancellationToken);
        GiveHeldMailNewTurns(endpoint, () => true);
    }

    // Mail held under the old limits, or until the pause would have ended, keeps the turn it was given. Once the
    // address is saved, its held mail asks for new turns, spaced by the limits now in force.
    private static void GiveHeldMailNewTurns(OmnichannelChannelEndpoint endpoint, Func<bool> isSaved)
    {
        if (string.IsNullOrEmpty(endpoint.ItemId) || string.IsNullOrEmpty(endpoint.Value) || ShellScope.Current is null)
        {
            return;
        }

        var addressId = endpoint.ItemId;
        var serviceAddress = endpoint.Value;

        ShellScope.AddDeferredTask(async scope =>
        {
            // Read once every editor has run: a save that was refused changed no limits.
            if (isSaved is not null && !isSaved())
            {
                return;
            }

            await scope.ServiceProvider.GetRequiredService<IEmailSendingGovernor>().ResetTurnsAsync(addressId);

            if (scope.ServiceProvider.GetService<IMessagingOutbox>() is { } outbox)
            {
                await outbox.BringForwardAsync(EmailChannelConstants.ChannelName, serviceAddress);
            }
        });
    }

    // A password left empty keeps the one stored, so the form never has to show it back, but only while the server,
    // port, security and user name stay the ones it was saved with. Otherwise anybody who may edit the address could
    // point it at a server of their own and have the site send them the password the next time it connects.
    private EmailServerSettings Update(
        EmailServerSettings server,
        string host,
        int port,
        EmailConnectionSecurity security,
        string userName,
        string password,
        int defaultPort,
        int implicitTlsPort,
        out bool passwordDropped)
    {
        server ??= new EmailServerSettings();
        passwordDropped = false;

        var saved = new EmailServerSettings
        {
            Host = server.Host,
            Port = server.Port,
            Security = server.Security,
            UserName = server.UserName,
        };

        server.Host = host?.Trim();
        server.Port = Math.Clamp(port, 0, 65535);
        server.Security = security;
        server.UserName = userName?.Trim();

        if (!string.IsNullOrEmpty(password))
        {
            server.Password = EmailServerConnection.ProtectPassword(_secretProtector, server, defaultPort, implicitTlsPort, password);
        }
        else if (!string.IsNullOrEmpty(server.Password) && !EmailServerConnection.IsSameAccount(saved, server, defaultPort, implicitTlsPort))
        {
            server.Password = null;
            passwordDropped = !string.IsNullOrEmpty(server.UserName);
        }

        if (string.IsNullOrEmpty(server.UserName))
        {
            server.Password = null;
        }

        return server;
    }
}
