using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Tickets.Assets.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Assets.Endpoints;

/// <summary>
/// The search behind the ticket page's asset picker: the assets of the ticket's account and the business's own, found
/// by name, number or serial number, so every one of them can be linked, not only the first ones listed.
/// </summary>
internal static class TicketAssetSearchEndpoints
{
    /// <summary>
    /// The name of the search route.
    /// </summary>
    public const string RouteName = "CrestApps.Tickets.AssetSearch";

    private const int MaxResults = 50;

    /// <summary>
    /// Maps the search endpoint.
    /// </summary>
    /// <param name="builder">The endpoint route builder.</param>
    /// <returns>The builder.</returns>
    public static IEndpointRouteBuilder AddTicketAssetSearchEndpoints(this IEndpointRouteBuilder builder)
    {
        builder.MapGet("Admin/api/crestapps/tickets/assets/search", (Delegate)SearchAsync)
            .RequireAuthorization()
            .WithName(RouteName);

        return builder;
    }

    internal static async Task<IResult> SearchAsync(
        string ticketId,
        string query,
        HttpContext httpContext,
        IAuthorizationService authorizationService,
        ITicketService tickets,
        ITicketAccessService access,
        AssetStore assets)
    {
        var cancellationToken = httpContext.RequestAborted;

        if (string.IsNullOrEmpty(ticketId) || await tickets.GetAsync(ticketId) is not { } ticket)
        {
            return Results.NotFound();
        }

        if (!await access.CanAsync(httpContext.User, ticket, TicketOperation.Edit, cancellationToken)
            || !await authorizationService.AuthorizeAsync(httpContext.User, AssetsPermissions.ViewAssets))
        {
            return Results.Forbid();
        }

        var part = ticket.GetOrCreate<TicketPart>();
        var linked = (part.Links ?? [])
            .Where(link => string.Equals(link.Kind, TicketsCmdbConstants.LinkKinds.AffectsAsset, StringComparison.OrdinalIgnoreCase))
            .Select(link => link.Record.Id)
            .ToHashSet(StringComparer.Ordinal);
        var found = await assets.SearchForAccountAsync(string.IsNullOrWhiteSpace(query) ? null : query.Trim(), part.AccountId, MaxResults, cancellationToken);

        return Results.Ok(found
            .Where(asset => !linked.Contains(asset.ItemId) && TicketAssetPanel.IsVisible(asset, part.AccountId))
            .Select(asset => new
            {
                value = asset.ItemId,
                text = string.IsNullOrEmpty(asset.Number) ? asset.Name : $"{asset.Name} ({asset.Number})",
                secondaryText = asset.SerialNumber,
            }));
    }
}
