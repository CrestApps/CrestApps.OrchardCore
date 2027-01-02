using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// Builds the drop-downs of the ticket settings whose records come from a service instead of a catalog.
/// </summary>
public static class TicketSelectListExtensions
{
    /// <summary>
    /// Lists the ticket templates as the choices of a drop-down.
    /// </summary>
    /// <param name="templates">The template service.</param>
    /// <param name="selectedId">The template chosen now, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The choices.</returns>
    public static async Task<List<SelectListItem>> GetSelectListAsync(this ITicketTemplateService templates, string selectedId = null, CancellationToken cancellationToken = default)
        => [.. (await templates.ListAsync(cancellationToken: cancellationToken)).Select(template => new SelectListItem(template.Name, template.ItemId, template.ItemId == selectedId))];

    /// <summary>
    /// Lists the categories of ticket types as the choices of a drop-down, each under its type's name.
    /// </summary>
    /// <param name="categories">The category service.</param>
    /// <param name="types">The ticket types.</param>
    /// <param name="selectedId">The category chosen now, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The choices.</returns>
    public static async Task<List<SelectListItem>> GetSelectListAsync(this ITicketCategoryService categories, IEnumerable<ContentTypeDefinition> types, string selectedId = null, CancellationToken cancellationToken = default)
    {
        var items = new List<SelectListItem>();

        foreach (var type in types)
        {
            var group = new SelectListGroup { Name = type.DisplayName };

            foreach (var category in await categories.ListAsync(type.Name, cancellationToken: cancellationToken))
            {
                items.Add(new SelectListItem(category.PathText, category.Id, category.Id == selectedId) { Group = group });
            }
        }

        return items;
    }
}
