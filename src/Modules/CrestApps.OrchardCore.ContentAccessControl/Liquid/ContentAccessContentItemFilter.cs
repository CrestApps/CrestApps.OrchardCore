using CrestApps.OrchardCore.ContentAccessControl.Services;
using Fluid;
using Fluid.Values;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Liquid;

namespace CrestApps.OrchardCore.ContentAccessControl.Liquid;

/// <summary>
/// Replaces Orchard Core's <c>content_item_id</c> Liquid filter, which templates use to load the items a content picker
/// holds (<c>Model.ContentItem.Content.Article.Related.ContentItemIds | content_item_id</c>) or an item by its id, with no
/// check. The ids are checked against <c>ContentAccessRoleIndex</c> in one query before anything is loaded, and each item
/// loaded is authorized: an item the reader may not view is left out of a list, in the order given, and a single one
/// comes back empty.
/// </summary>
internal sealed class ContentAccessContentItemFilter : ILiquidFilter
{
    /// <summary>
    /// The name of Orchard Core's filter.
    /// </summary>
    public const string Name = "content_item_id";

    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly IContentAccessQueryFilter _filter;

    public ContentAccessContentItemFilter(IContentManager contentManager, IAuthorizationService authorizationService, IContentAccessQueryFilter filter)
    {
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _filter = filter;
    }

    public async ValueTask<FluidValue> ProcessAsync(FluidValue input, FilterArguments arguments, LiquidTemplateContext ctx)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(ctx);

        var reader = _filter.GetReader();

        if (input.Type == FluidValues.Array)
        {
            var ids = new List<string>();

            await foreach (var value in input.EnumerateAsync(ctx))
            {
                ids.Add(value.ToStringValue(ctx));
            }

            var hidden = await _filter.GetHiddenAsync(ids, reader);
            var items = await _contentManager.GetAsync(ids.Where(id => !hidden.Contains(id)), null);
            var allowed = new List<ContentItem>();

            foreach (var item in items)
            {
                if (item is not null && await _authorizationService.AuthorizeAsync(reader, CommonPermissions.ViewContent, item))
                {
                    allowed.Add(item);
                }
            }

            return FluidValue.Create(allowed, ctx.Options);
        }

        var contentItemId = input.ToStringValue(ctx);

        if ((await _filter.GetHiddenAsync([contentItemId], reader)).Count > 0)
        {
            return NilValue.Instance;
        }

        var contentItem = await _contentManager.GetAsync(contentItemId, null);

        if (contentItem is not null && !await _authorizationService.AuthorizeAsync(reader, CommonPermissions.ViewContent, contentItem))
        {
            return NilValue.Instance;
        }

        return FluidValue.Create(contentItem, ctx.Options);
    }
}
