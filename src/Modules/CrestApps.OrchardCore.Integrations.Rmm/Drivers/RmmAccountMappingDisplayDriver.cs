using CrestApps.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using CrestApps.OrchardCore.Integrations.Rmm.ViewModels;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Integrations.Rmm.Drivers;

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
