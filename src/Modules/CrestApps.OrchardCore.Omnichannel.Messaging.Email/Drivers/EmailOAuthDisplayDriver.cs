using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Drivers;

/// <summary>
/// Adds the OAuth sign-in to the Email tab of an email address: the provider, the app registration (a Data Connection),
/// the Microsoft tenant, whether IMAP and SMTP use it, who signed in and whether the sign-in still works, and the
/// <b>Sign In</b> button.
/// </summary>
internal sealed class EmailOAuthDisplayDriver : DisplayDriver<OmnichannelChannelEndpoint>
{
    private readonly IDataConnectionResolver _connections;
    private readonly ICatalog<EmailMailboxSyncState> _syncStates;

    internal readonly IStringLocalizer S;

    public EmailOAuthDisplayDriver(
        IDataConnectionResolver connections,
        ICatalog<EmailMailboxSyncState> syncStates,
        IStringLocalizer<EmailOAuthDisplayDriver> stringLocalizer)
    {
        _connections = connections;
        _syncStates = syncStates;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(OmnichannelChannelEndpoint endpoint, BuildEditorContext context)
    {
        if (!IsEmailAddress(endpoint))
        {
            return null;
        }

        return Initialize<EmailOAuthViewModel>("EmailOAuth_Edit", async model =>
        {
            var connection = endpoint.TryGet<EmailAddressSettings>(out var settings) && settings.OAuth is { } stored ? stored : new EmailOAuthConnection();

            model.AddressId = endpoint.ItemId;
            model.Provider = connection.Provider;
            model.ConnectionId = connection.ConnectionId;
            model.TenantId = connection.TenantId;
            model.UseForImap = connection.UseForImap;
            model.UseForSmtp = connection.UseForSmtp;
            model.Account = connection.Account;
            model.IsConnected = connection.IsConnected;
            model.ConnectedUtc = connection.ConnectedUtc;

            if (!string.IsNullOrEmpty(endpoint.ItemId) && await _syncStates.FindByIdAsync(endpoint.ItemId) is { OAuthDisabledUtc: not null } state)
            {
                model.DisabledUtc = state.OAuthDisabledUtc;
                model.DisabledReason = state.OAuthDisabledReason;
            }

            model.Providers =
            [
                new SelectListItem(S["Passwords (no OAuth)"], string.Empty),
                new SelectListItem(S["Microsoft 365"], EmailOAuthProviders.Microsoft),
                new SelectListItem(S["Google Workspace or Gmail"], EmailOAuthProviders.Google),
            ];

            model.Connections = (await _connections.ListAsync([DataConnectorConstants.Connectors.HttpApi]))
                .Select(item => new SelectListItem(string.IsNullOrWhiteSpace(item.DisplayText) ? item.Name : item.DisplayText, item.ItemId))
                .ToArray();
        }).Location("Content:3%Email;3");
    }

    public override async Task<IDisplayResult> UpdateAsync(OmnichannelChannelEndpoint endpoint, UpdateEditorContext context)
    {
        if (!IsEmailAddress(endpoint))
        {
            return Edit(endpoint, context);
        }

        var model = new EmailOAuthViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var settings = endpoint.TryGet<EmailAddressSettings>(out var stored) ? stored : new EmailAddressSettings();
        var connection = settings.OAuth ?? new EmailOAuthConnection();
        var provider = string.IsNullOrWhiteSpace(model.Provider) ? null : model.Provider.Trim();

        if (provider is not null && provider is not EmailOAuthProviders.Microsoft and not EmailOAuthProviders.Google)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Provider), S["Choose Microsoft 365 or Google."]);
        }

        if (provider is not null && string.IsNullOrWhiteSpace(model.ConnectionId))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ConnectionId), S["Choose the app registration the address signs in with."]);
        }

        // A sign-in is for one provider and one app registration: changing either asks for a new sign-in.
        if (!string.Equals(connection.Provider, provider, StringComparison.Ordinal) || !string.Equals(connection.ConnectionId, model.ConnectionId?.Trim(), StringComparison.Ordinal))
        {
            connection.Status = EmailOAuthStatus.NotConnected;
            connection.Account = null;
            connection.ConnectedUtc = null;
        }

        connection.Provider = provider;
        connection.ConnectionId = string.IsNullOrWhiteSpace(model.ConnectionId) ? null : model.ConnectionId.Trim();
        connection.TenantId = string.IsNullOrWhiteSpace(model.TenantId) ? null : model.TenantId.Trim();
        connection.UseForImap = model.UseForImap;
        connection.UseForSmtp = model.UseForSmtp;
        settings.OAuth = connection;

        endpoint.Put(settings);

        return Edit(endpoint, context);
    }

    private static bool IsEmailAddress(OmnichannelChannelEndpoint endpoint)
        => string.Equals(endpoint.GetAddressType(), OmnichannelAddressTypes.EmailAddress, StringComparison.OrdinalIgnoreCase);
}
