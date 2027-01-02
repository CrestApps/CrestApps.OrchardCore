using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.DataConnectors.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using CrestApps.OrchardCore.Integrations.Rmm.ViewModels;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Integrations.Rmm.Drivers;

/// <summary>
/// Shows an RMM connection in its list (List and Grid layouts), and its editor.
/// </summary>
public sealed class RmmConnectionDisplayDriver : DisplayDriver<RmmConnection>
{
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<RmmConnectionDisplayDriver>("Connection");

    private readonly IEnumerable<IRmmProvider> _providers;
    private readonly ICatalog<TicketDesk> _desks;
    private readonly IDataConnectionStore _dataConnections;
    private readonly IDataConnectionSecretManager _secrets;
    private readonly IServiceProvider _services;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly LinkGenerator _linkGenerator;
    private readonly IStringLocalizerFactory _localizerFactory;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmConnectionDisplayDriver"/> class.
    /// </summary>
    public RmmConnectionDisplayDriver(
        IEnumerable<IRmmProvider> providers,
        ICatalog<TicketDesk> desks,
        IDataConnectionStore dataConnections,
        IDataConnectionSecretManager secrets,
        IServiceProvider services,
        IHttpContextAccessor httpContextAccessor,
        LinkGenerator linkGenerator,
        IStringLocalizerFactory localizerFactory,
        IStringLocalizer<RmmConnectionDisplayDriver> stringLocalizer)
    {
        _providers = providers;
        _desks = desks;
        _dataConnections = dataConnections;
        _secrets = secrets;
        _services = services;
        _httpContextAccessor = httpContextAccessor;
        _linkGenerator = linkGenerator;
        _localizerFactory = localizerFactory;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(RmmConnection connection, BuildDisplayContext context)
    {
        if (!RmmRows.IsRow(context))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        RmmRows.Mark(context, connection.Name);

        return CombineAsync(
            View("RmmConnection_Fields_SummaryAdmin", connection)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("RmmConnection_Tags_SummaryAdmin", connection)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("RmmConnection_Buttons_SummaryAdmin", connection.ItemId).Location("Actions:5"),
            View("RmmConnection_ActionsMenu_SummaryAdmin", connection.ItemId).Location("ActionsMenu:10"));
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(RmmConnection connection, BuildEditorContext context)
        => Initialize<RmmConnectionViewModel>("RmmConnectionFields_Edit", async model =>
        {
            model.Name = connection.Name;
            model.Provider = connection.Provider;
            model.DataConnectionId = connection.DataConnectionId;
            model.Enabled = connection.Enabled;
            model.DeskId = connection.DeskId;
            model.TriageDeskId = connection.TriageDeskId;
            model.AutoResolve = connection.AutoResolve;
            model.AssetTypeId = connection.AssetTypeId;

            var provider = _providers.FirstOrDefault(candidate => string.Equals(candidate.Name, connection.Provider, StringComparison.OrdinalIgnoreCase));
            model.SignatureHeader = provider?.SignatureHeader;
            model.Providers = [.. _providers.Select(candidate => new SelectListItem(_localizerFactory.Localize(candidate.DisplayName).Value, candidate.Name, candidate.Name == connection.Provider))];

            if (!context.IsNew && _httpContextAccessor.HttpContext is { } httpContext)
            {
                model.WebhookUrl = _linkGenerator.GetUriByName(httpContext, RmmConstants.WebhookRouteName, new { connectionId = connection.ItemId });
            }

            var dataConnections = await _dataConnections.ListAsync();
            var webhookKey = dataConnections.FirstOrDefault(dataConnection => dataConnection.ItemId == connection.DataConnectionId) is { } current
                ? _secrets.GetStored(current, RmmConstants.WebhookSecretName)
                : default;

            model.WebhookKey = webhookKey.ToInput();
            model.HasWebhookKey = webhookKey.IsSet;
            model.DataConnections =
            [
                new SelectListItem(S["Choose a data connection"], string.Empty, string.IsNullOrEmpty(connection.DataConnectionId)),
                .. dataConnections
                    .Where(dataConnection => dataConnection.Connector == DataConnectorConstants.Connectors.HttpApi)
                    .Select(dataConnection => new SelectListItem(dataConnection.DisplayText ?? dataConnection.Name, dataConnection.ItemId, dataConnection.ItemId == connection.DataConnectionId)),
            ];

            model.Desks = await RmmRows.DesksAsync(_desks, null, S["Choose a desk"]);

            var assetTypes = _services.GetService<ICatalog<AssetType>>() is { } types ? await types.GetAllAsync() : [];
            model.AssetTypes =
            [
                new SelectListItem(S["Don't create assets"], string.Empty, string.IsNullOrEmpty(connection.AssetTypeId)),
                .. assetTypes
                    .OrderBy(type => type.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(type => new SelectListItem(type.Name, type.ItemId, type.ItemId == connection.AssetTypeId)),
            ];
        }).Location(l => l.Zone("Content", "1").Card(_connectionSource, "10"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(RmmConnection connection, UpdateEditorContext context)
    {
        var model = new RmmConnectionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var formerDataConnectionId = connection.DataConnectionId;

        connection.Name = model.Name?.Trim();
        connection.Provider = RmmRows.Clean(model.Provider);
        connection.DataConnectionId = RmmRows.Clean(model.DataConnectionId);
        connection.Enabled = model.Enabled;
        connection.DeskId = RmmRows.Clean(model.DeskId);
        connection.TriageDeskId = RmmRows.Clean(model.TriageDeskId);
        connection.AutoResolve = model.AutoResolve;
        connection.AssetTypeId = RmmRows.Clean(model.AssetTypeId);

        await ApplyWebhookKeyAsync(connection, model, formerDataConnectionId, context);

        return Edit(connection, context);
    }

    // The webhook key is a secret of the data connection, as its client secret is.
    private async Task ApplyWebhookKeyAsync(RmmConnection connection, RmmConnectionViewModel model, string formerDataConnectionId, UpdateEditorContext context)
    {
        // The box and its Remove checkbox described the key of the data connection the page was opened with, so when
        // another one is chosen, only a key entered now applies to it.
        var isSameDataConnection = string.Equals(connection.DataConnectionId, formerDataConnectionId, StringComparison.Ordinal);
        var formerDataConnection = await FindDataConnectionAsync(formerDataConnectionId);
        var formerSecretName = formerDataConnection is null ? null : _secrets.GetStored(formerDataConnection, RmmConstants.WebhookSecretName).SecretName;
        var isKeyEntered = IsKeyEntered(model.WebhookKey, formerSecretName);

        if (!isSameDataConnection && !isKeyEntered)
        {
            return;
        }

        var dataConnection = isSameDataConnection ? formerDataConnection : await FindDataConnectionAsync(connection.DataConnectionId);

        if (dataConnection is null)
        {
            if (isKeyEntered)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.WebhookKey), S["Choose a data connection to keep the webhook key with, then enter the key again."]);
            }

            return;
        }

        var stored = _secrets.GetStored(dataConnection, RmmConstants.WebhookSecretName);

        await _secrets.ApplyAsync(
            dataConnection,
            RmmConstants.WebhookSecretName,
            model.WebhookKey,
            context.Updater.ModelState,
            $"{Prefix}.{nameof(model.WebhookKey)}",
            remove: isSameDataConnection && model.RemoveWebhookKey);

        if (_secrets.GetStored(dataConnection, RmmConstants.WebhookSecretName) != stored)
        {
            await _dataConnections.UpdateAsync(dataConnection);
        }
    }

    private async Task<DataConnection> FindDataConnectionAsync(string dataConnectionId)
        => string.IsNullOrEmpty(dataConnectionId) ? null : await _dataConnections.FindByIdAsync(dataConnectionId);

    private static bool IsKeyEntered(SecretInputViewModel posted, string formerSecretName)
        => posted?.Source == SecretInputSource.Secret
            ? !string.IsNullOrWhiteSpace(posted.SecretName) && !string.Equals(posted.SecretName, formerSecretName, StringComparison.Ordinal)
            : !string.IsNullOrWhiteSpace(posted?.Value);
}
