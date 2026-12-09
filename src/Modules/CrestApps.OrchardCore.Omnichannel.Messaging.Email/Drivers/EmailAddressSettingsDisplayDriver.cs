using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Deliverability;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Transports;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.ViewModels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Email.Services;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Drivers;

/// <summary>
/// Adds the email settings to an email address in the address list: how it sends (Orchard Core's email service or its
/// own SMTP server), the sender name, signature and default subject, and how its mail reaches the workspace (a provider
/// webhook or its mailbox over IMAP).
/// </summary>
internal sealed class EmailAddressSettingsDisplayDriver : DisplayDriver<OmnichannelChannelEndpoint>
{
    private readonly IEnumerable<IEmailTransport> _transports;
    private readonly IOptionsMonitor<EmailProviderOptions> _providerOptions;
    private readonly IEmailSecretProtector _secretProtector;
    private readonly IEmailWebhookUrls _webhookUrls;
    private readonly ICatalog<EmailMailboxSyncState> _syncStates;
    private readonly IEmailSendingGovernor _governor;
    private readonly EmailAddressSettingsEditor _editor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailAddressSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="transports">The registered sending transports.</param>
    /// <param name="providerOptions">Orchard Core's email providers.</param>
    /// <param name="secretProtector">The protector passwords are stored with.</param>
    /// <param name="webhookUrls">The builder of the inbound webhook URLs.</param>
    /// <param name="syncStates">The mailbox read states, shown on the card.</param>
    /// <param name="governor">The sending governor, which reports the address's sending health.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EmailAddressSettingsDisplayDriver(
        IEnumerable<IEmailTransport> transports,
        IOptionsMonitor<EmailProviderOptions> providerOptions,
        IEmailSecretProtector secretProtector,
        IEmailWebhookUrls webhookUrls,
        ICatalog<EmailMailboxSyncState> syncStates,
        IEmailSendingGovernor governor,
        EmailAddressSettingsEditor editor,
        IStringLocalizer<EmailAddressSettingsDisplayDriver> stringLocalizer)
    {
        _transports = transports;
        _providerOptions = providerOptions;
        _secretProtector = secretProtector;
        _webhookUrls = webhookUrls;
        _syncStates = syncStates;
        _governor = governor;
        _editor = editor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(OmnichannelChannelEndpoint endpoint, BuildEditorContext context)
    {
        if (!IsEmailAddress(endpoint))
        {
            return null;
        }

        return Initialize<EmailAddressSettingsViewModel>("EmailAddressSettings_Edit", async model =>
        {
            var settings = endpoint.TryGet<EmailAddressSettings>(out var stored) ? stored : new EmailAddressSettings();

            EmailAddressSettingsEditor.Populate(model, endpoint);
            model.WebhookUrls = await _webhookUrls.GetAllAsync();

            // A new address has sent nothing; its health shows once it exists.
            if (!string.IsNullOrEmpty(endpoint.ItemId))
            {
                model.Health = await _governor.GetHealthAsync(endpoint, settings);
            }

            if (!string.IsNullOrEmpty(endpoint.ItemId) && await _syncStates.FindByIdAsync(endpoint.ItemId) is { } state)
            {
                model.MailboxLastSucceededUtc = state.LastSucceededUtc;
                model.MailboxLastError = state.ConsecutiveFailures > 0 ? state.LastError : null;
            }

            model.Transports = _transports
                .Select(transport => new SelectListItem(transport.DisplayName.Value, transport.Name))
                .ToArray();

            model.Providers = _providerOptions.CurrentValue.Providers
                .Where(entry => entry.Value.IsEnabled)
                .Select(entry => new SelectListItem(entry.Key, entry.Key))
                .OrderBy(item => item.Text)
                .ToArray();
        }).Location("Content:1%Email;3");
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(OmnichannelChannelEndpoint endpoint, UpdateEditorContext context)
    {
        if (!IsEmailAddress(endpoint))
        {
            return Edit(endpoint, context);
        }

        var model = new EmailAddressSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var modelState = context.Updater.ModelState;

        // Whether the settings can work is checked by EmailAddressSettingsRule, which a recipe import runs too.
        var errors = await _editor.ApplyAsync(endpoint, model, () => modelState.IsValid);

        // The only values the card refuses are a password that must be typed again: only the card has a password box
        // left blank to keep the stored one, so only the card can drop it when the server changes.
        foreach (var (field, message) in errors)
        {
            if (field == nameof(model.SmtpPassword))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.SmtpPassword), message);
            }
            else
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.ImapPassword), message);
            }
        }

        return Edit(endpoint, context);
    }

    // Shown on every email address and kept visible by the editor only while the address is used for email.
    private static bool IsEmailAddress(OmnichannelChannelEndpoint endpoint)
        => string.Equals(endpoint.GetAddressType(), OmnichannelAddressTypes.EmailAddress, StringComparison.OrdinalIgnoreCase);
}
