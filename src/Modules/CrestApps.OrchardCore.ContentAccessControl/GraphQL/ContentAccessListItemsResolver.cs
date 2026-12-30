using CrestApps.OrchardCore.ContentAccessControl.Services;
using GraphQL;
using GraphQL.Resolvers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Apis.GraphQL.Resolvers;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Contents;
using OrchardCore.Lists.Indexes;
using OrchardCore.Lists.Models;
using YesSql;

namespace CrestApps.OrchardCore.ContentAccessControl.GraphQL;

/// <summary>
/// Replaces the resolver of a list part's <c>contentItems</c> GraphQL field, which loads the list's published items with
/// no check of its own. The same query (in list order, from <c>skip</c>, <c>first</c> of them) keeps to the items the
/// reader may open, with <c>ContentAccessRoleIndex</c>, so each page is a full page; each item is still checked. Each
/// list is read on its own, so <c>skip</c> and <c>first</c> page through that list.
/// </summary>
internal static class ContentAccessListItemsResolver
{
    /// <summary>
    /// The name of the list part's field.
    /// </summary>
    public const string FieldName = "contentItems";

    private const int DefaultFirst = 10;

    /// <summary>
    /// Creates the resolver, run under the GraphQL request's lock as Orchard Core runs its own, since the YesSql session
    /// is not shared safely between fields resolved at once.
    /// </summary>
    /// <returns>The resolver.</returns>
    public static IFieldResolver Create()
        => new LockedAsyncFieldResolver<ListPart, IEnumerable<ContentItem>>(ResolveAsync);

    /// <summary>
    /// Reads a page of the list's published items that the reader may open.
    /// </summary>
    /// <param name="context">The field's context.</param>
    /// <returns>The items.</returns>
    internal static async ValueTask<IEnumerable<ContentItem>> ResolveAsync(IResolveFieldContext<ListPart> context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var listContentItemId = context.Source?.ContentItem?.ContentItemId;

        if (string.IsNullOrEmpty(listContentItemId))
        {
            return [];
        }

        var services = context.RequestServices;
        var filter = services.GetRequiredService<IContentAccessQueryFilter>();
        var reader = filter.GetReader();
        var skip = Math.Max(0, context.GetArgument("skip", 0));
        var first = Math.Max(0, context.GetArgument("first", DefaultFirst));

        IQuery<ContentItem> query = services.GetRequiredService<ISession>().Query<ContentItem>()
            .With<ContainedPartIndex>(index => index.ListContentItemId == listContentItemId)
            .OrderBy(index => index.Order)
            .ThenBy(index => index.Id);

        query.With<ContentItemIndex>(index => index.Published);

        if (await filter.GetReadablePredicateAsync(reader, context.CancellationToken) is { } readable)
        {
            query.With<ContentItemIndex>(readable);
        }

        var items = await query.Skip(skip).Take(first).ListAsync(context.CancellationToken);
        var authorizationService = services.GetRequiredService<IAuthorizationService>();
        var allowed = new List<ContentItem>(items.Count);

        foreach (var item in items)
        {
            if (await authorizationService.AuthorizeAsync(reader, CommonPermissions.ViewContent, item))
            {
                allowed.Add(item);
            }
        }

        return allowed;
    }
}
