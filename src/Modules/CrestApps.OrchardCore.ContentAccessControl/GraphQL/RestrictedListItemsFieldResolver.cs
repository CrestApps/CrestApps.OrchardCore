using System.Security.Claims;
using GraphQL;
using GraphQL.Resolvers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.ContentAccessControl.GraphQL;

/// <summary>
/// Wraps the resolver of a list part's <c>contentItems</c> GraphQL field, which loads the list's items with no check of
/// its own, and leaves out each item the reader may not view. The items are loaded in one batch for every list of the
/// request before this runs, so a page of a list can hold fewer items than <c>first</c>.
/// </summary>
internal sealed class RestrictedListItemsFieldResolver : IFieldResolver
{
    /// <summary>
    /// The name of the list part's field.
    /// </summary>
    public const string FieldName = "contentItems";

    private readonly IFieldResolver _inner;

    public RestrictedListItemsFieldResolver(IFieldResolver inner)
    {
        _inner = inner;
    }

    public async ValueTask<object> ResolveAsync(IResolveFieldContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var value = await _inner.ResolveAsync(context);

        if (value is not IEnumerable<ContentItem> items)
        {
            return value;
        }

        var authorizationService = context.RequestServices?.GetService<IAuthorizationService>();

        if (authorizationService is null)
        {
            return Array.Empty<ContentItem>();
        }

        var user = context.RequestServices.GetService<IHttpContextAccessor>()?.HttpContext?.User ?? new ClaimsPrincipal(new ClaimsIdentity());
        var allowed = new List<ContentItem>();

        foreach (var item in items)
        {
            if (item is not null && await authorizationService.AuthorizeAsync(user, CommonPermissions.ViewContent, item))
            {
                allowed.Add(item);
            }
        }

        return allowed;
    }
}
