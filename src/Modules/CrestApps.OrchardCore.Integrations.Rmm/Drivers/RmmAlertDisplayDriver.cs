using CrestApps.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.ViewModels;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Integrations.Rmm.Drivers;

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
