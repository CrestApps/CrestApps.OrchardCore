using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;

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
