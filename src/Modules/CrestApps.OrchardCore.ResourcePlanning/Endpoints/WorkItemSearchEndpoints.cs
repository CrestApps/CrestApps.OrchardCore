using CrestApps.OrchardCore.ResourcePlanning.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CrestApps.OrchardCore.ResourcePlanning.Endpoints;

/// <summary>
/// The search behind the allocation editor's work picker: open work the user may see, project tasks, tickets with a
/// planned start and field visits, found by what is typed, so every item can be picked, not only the first ones listed.
/// </summary>
internal static class WorkItemSearchEndpoints
{
    /// <summary>
    /// The name of the search route.
    /// </summary>
    public const string RouteName = "CrestApps.ResourcePlanning.WorkItemSearch";

    private const int MaxResults = 50;

    /// <summary>
    /// Maps the search endpoint.
    /// </summary>
    /// <param name="builder">The endpoint route builder.</param>
    /// <returns>The builder.</returns>
    public static IEndpointRouteBuilder AddWorkItemSearchEndpoints(this IEndpointRouteBuilder builder)
    {
        builder.MapGet("Admin/api/crestapps/resource-planning/work-items/search", (Delegate)SearchAsync)
            .RequireAuthorization()
            .WithName(RouteName);

        return builder;
    }

    internal static async Task<IResult> SearchAsync(string query, HttpContext httpContext, IAuthorizationService authorizationService, IWorkItemDirectory workItems)
    {
        if (!await authorizationService.AuthorizeAsync(httpContext.User, ResourcePlanningPermissions.ManageAllocations))
        {
            return Results.Forbid();
        }

        var found = await workItems.SearchAsync(string.IsNullOrWhiteSpace(query) ? null : query.Trim(), null, httpContext.User, MaxResults, httpContext.RequestAborted);

        // Work the user may not see is never offered: its title is masked and they can't book against it.
        return Results.Ok(found
            .Where(item => item.CanView)
            .Select(item => new
            {
                value = item.Item.ToString(),
                text = $"{item.Number} {item.Title}".Trim(),
                secondaryText = item.ParentTitle,
            }));
    }
}
