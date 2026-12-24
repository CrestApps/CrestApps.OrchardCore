using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.DataConnectors.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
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
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Integrations.Rmm.Drivers;

/// <summary>
/// The row zones every RMM list shares.
/// </summary>
internal static class RmmRows
{
    public static void Mark(BuildDisplayContext context, string filterValue)
    {
        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = (filterValue ?? string.Empty).ToLowerInvariant();
        }
    }

    public static bool IsRow(BuildDisplayContext context)
        => context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid;

    public static async Task<IList<SelectListItem>> DesksAsync(ICatalog<TicketDesk> desks, string selected, LocalizedString none)
        =>
        [
            new SelectListItem(none, string.Empty, string.IsNullOrEmpty(selected)),
            .. (await desks.GetAllAsync())
                .OrderBy(desk => desk.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(desk => new SelectListItem(desk.Name, desk.ItemId, desk.ItemId == selected)),
        ];

    public static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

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

/// <summary>
/// Shows an account mapping in its list (List and Grid layouts), and its editor.
/// </summary>
public sealed class RmmAccountMappingDisplayDriver : DisplayDriver<RmmAccountMapping>
{
    private static readonly LocalizationSource _mappingSource = LocalizationSource.Create<RmmAccountMappingDisplayDriver>("Mapping");

    private readonly RmmConnectionStore _connections;
    private readonly IRmmSyncService _sync;
    private readonly ICatalog<TicketDesk> _desks;
    private readonly IContentManager _contentManager;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmAccountMappingDisplayDriver"/> class.
    /// </summary>
    public RmmAccountMappingDisplayDriver(
        RmmConnectionStore connections,
        IRmmSyncService sync,
        ICatalog<TicketDesk> desks,
        IContentManager contentManager,
        IStringLocalizer<RmmAccountMappingDisplayDriver> stringLocalizer)
    {
        _connections = connections;
        _sync = sync;
        _desks = desks;
        _contentManager = contentManager;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> DisplayAsync(RmmAccountMapping mapping, BuildDisplayContext context)
    {
        if (!RmmRows.IsRow(context))
        {
            return null;
        }

        var connection = await _connections.FindByIdAsync(mapping.ConnectionId);
        var account = string.IsNullOrEmpty(mapping.AccountId) ? null : await _contentManager.GetAsync(mapping.AccountId, VersionOptions.Latest);
        var row = new RmmAccountMappingRow(mapping, connection?.Name, account?.DisplayText);

        RmmRows.Mark(context, $"{mapping.ExternalOrganizationName} {mapping.ExternalOrganizationId} {row.AccountName} {row.ConnectionName}");

        return Combine(
            View("RmmAccountMapping_Fields_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("RmmAccountMapping_Tags_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("RmmAccountMapping_Buttons_SummaryAdmin", mapping.ItemId).Location("Actions:5"),
            View("RmmAccountMapping_ActionsMenu_SummaryAdmin", mapping.ItemId).Location("ActionsMenu:10"));
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(RmmAccountMapping mapping, BuildEditorContext context)
        => Initialize<RmmAccountMappingViewModel>("RmmAccountMappingFields_Edit", async model =>
        {
            model.ConnectionId = mapping.ConnectionId;
            model.ExternalOrganizationId = mapping.ExternalOrganizationId;
            model.ExternalOrganizationName = mapping.ExternalOrganizationName;
            model.AccountId = mapping.AccountId;
            model.DeskId = mapping.DeskId;

            if (!string.IsNullOrEmpty(mapping.AccountId) && await _contentManager.GetAsync(mapping.AccountId, VersionOptions.Latest) is { } account)
            {
                model.AccountName = account.DisplayText;
            }

            var connections = await _connections.GetAllAsync();
            model.Connections =
            [
                .. connections
                    .OrderBy(connection => connection.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(connection => new SelectListItem(connection.Name, connection.ItemId, connection.ItemId == mapping.ConnectionId)),
            ];

            // The organizations the chosen (or only) connection's tool lists; typed by id when it can't be reached.
            var connection = connections.FirstOrDefault(candidate => candidate.ItemId == mapping.ConnectionId) ?? (connections.Count == 1 ? connections.First() : null);

            if (connection is not null)
            {
                var organizations = await _sync.ListOrganizationsAsync(connection);
                model.Organizations =
                [
                    .. organizations
                        .OrderBy(organization => organization.Name, StringComparer.CurrentCultureIgnoreCase)
                        .Select(organization => new SelectListItem($"{organization.Name} ({organization.ExternalId})", organization.ExternalId, organization.ExternalId == mapping.ExternalOrganizationId)),
                ];
            }

            model.Desks = await RmmRows.DesksAsync(_desks, mapping.DeskId, S["The connection's desk"]);
        }).Location(l => l.Zone("Content", "1").Card(_mappingSource, "10"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(RmmAccountMapping mapping, UpdateEditorContext context)
    {
        var model = new RmmAccountMappingViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        mapping.ConnectionId = RmmRows.Clean(model.ConnectionId);
        mapping.ExternalOrganizationId = RmmRows.Clean(model.ExternalOrganizationId);
        mapping.AccountId = RmmRows.Clean(model.AccountId);
        mapping.DeskId = RmmRows.Clean(model.DeskId);
        mapping.ExternalOrganizationName = RmmRows.Clean(model.ExternalOrganizationName);

        // The organization's name, as the tool lists it, unless one was typed.
        if (mapping.ExternalOrganizationName is null && await _connections.FindByIdAsync(mapping.ConnectionId) is { } connection)
        {
            mapping.ExternalOrganizationName = (await _sync.ListOrganizationsAsync(connection))
                .FirstOrDefault(organization => organization.ExternalId == mapping.ExternalOrganizationId)?.Name;
        }

        return Edit(mapping, context);
    }
}

/// <summary>
/// Shows an RMM alert in its list (List and Grid layouts).
/// </summary>
public sealed class RmmAlertDisplayDriver : DisplayDriver<RmmAlert>
{
    private readonly RmmConnectionStore _connections;
    private readonly IContentManager _contentManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmAlertDisplayDriver"/> class.
    /// </summary>
    public RmmAlertDisplayDriver(RmmConnectionStore connections, IContentManager contentManager)
    {
        _connections = connections;
        _contentManager = contentManager;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> DisplayAsync(RmmAlert alert, BuildDisplayContext context)
    {
        if (!RmmRows.IsRow(context))
        {
            return null;
        }

        var connection = await _connections.FindByIdAsync(alert.ConnectionId);
        var account = string.IsNullOrEmpty(alert.AccountId) ? null : await _contentManager.GetAsync(alert.AccountId, VersionOptions.Latest);
        var row = new RmmAlertRow(alert, connection?.Name, account?.DisplayText);

        RmmRows.Mark(context, $"{alert.Title} {alert.DeviceName}");

        return Combine(
            View("RmmAlert_Fields_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("RmmAlert_Tags_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("RmmAlert_Buttons_SummaryAdmin", row).Location("Actions:5"));
    }
}
