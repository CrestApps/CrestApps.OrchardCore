using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Core.Models;
using OrchardCore.DisplayManagement.Descriptors;

namespace CrestApps.OrchardCore.Resources.Services;

/// <summary>
/// Adds the <c>CommerceAdminListFilters__{ListName}</c> alternate to the filters of an admin list's toolbar, so a theme
/// can override one list's filters. The shape keeps its earlier name so existing overrides still apply.
/// </summary>
internal sealed class AdminListFiltersShapeTableProvider : IShapeTableProvider
{
    /// <inheritdoc/>
    public ValueTask DiscoverAsync(ShapeTableBuilder builder)
    {
        builder.Describe(CommerceConstants.Shapes.AdminListFilters)
            .OnDisplaying(displaying =>
            {
                if (displaying.Shape is AdminListFiltersViewModel { ListName.Length: > 0 } model)
                {
                    displaying.Shape.Metadata.Alternates.Add($"{CommerceConstants.Shapes.AdminListFilters}__{model.ListName}");
                }
            });

        return ValueTask.CompletedTask;
    }
}
