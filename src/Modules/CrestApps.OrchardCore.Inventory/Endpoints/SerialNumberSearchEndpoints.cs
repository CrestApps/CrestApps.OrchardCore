using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Inventory.Endpoints;

/// <summary>
/// The search behind the serial number pickers, such as the Transfer form's, a shipment's and a work order's: up to 50
/// <c>{ value, text }</c> serial numbers of a stock item in stock, at a location or anywhere, whose number starts with
/// the query, the ones received first first.
/// </summary>
public static class SerialNumberSearchEndpoints
{
    public const string RouteName = InventoryConstants.RouteNames.SerialNumberSearch;

    private const int MaxResults = 50;

    public static IEndpointRouteBuilder AddSerialNumberSearchEndpoint(this IEndpointRouteBuilder builder)
    {
        var adminUrlPrefix = builder.ServiceProvider.GetRequiredService<IOptions<AdminOptions>>().Value.AdminUrlPrefix;

        builder.MapGet($"{adminUrlPrefix}/api/crestapps/inventory/serial-numbers/search", SearchAsync)
            .RequireAuthorization()
            .WithName(RouteName);

        return builder;
    }

    /// <summary>
    /// Gets the address of the search for a stock item's serial numbers, or <see langword="null"/> when serial numbers
    /// aren't tracked.
    /// </summary>
    /// <param name="links">The link generator.</param>
    /// <param name="httpContext">The current request.</param>
    /// <param name="stockItemId">The stock item.</param>
    /// <param name="locationId">The location, or <see langword="null"/> for every location.</param>
    /// <returns>The address.</returns>
    public static string GetSearchUrl(LinkGenerator links, HttpContext httpContext, string stockItemId, string locationId = null)
        => links.GetPathByName(httpContext, RouteName, new RouteValueDictionary { ["stockItemId"] = stockItemId, ["locationId"] = locationId });

    internal static async Task<IResult> SearchAsync(
        string stockItemId,
        string locationId,
        string query,
        HttpContext httpContext,
        IAuthorizationService authorizationService,
        IOptions<SerialNumberSearchOptions> options,
        TrackedUnitStore units,
        IInventoryLocationService locations)
    {
        if (!await CanSearchAsync(httpContext, authorizationService, options.Value))
        {
            return Results.Forbid();
        }

        var found = await units.ListSerialsInStockAsync(stockItemId, string.IsNullOrWhiteSpace(locationId) ? null : [locationId.Trim()], query?.Trim(), MaxResults, httpContext.RequestAborted);
        var names = (await locations.GetLocationsAsync()).ToDictionary(location => location.LocationId, location => location.Name, StringComparer.Ordinal);

        return Results.Ok(found.Select(unit => new
        {
            value = unit.Number,
            text = unit.Number,
            secondaryText = names.GetValueOrDefault(unit.LocationId) ?? unit.LocationId,
        }));
    }

    private static async Task<bool> CanSearchAsync(HttpContext httpContext, IAuthorizationService authorizationService, SerialNumberSearchOptions options)
    {
        if (await authorizationService.AuthorizeAsync(httpContext.User, InventoryPermissions.ViewInventory))
        {
            return true;
        }

        foreach (var permission in options.Permissions)
        {
            if (await authorizationService.AuthorizeAsync(httpContext.User, permission))
            {
                return true;
            }
        }

        return false;
    }
}
