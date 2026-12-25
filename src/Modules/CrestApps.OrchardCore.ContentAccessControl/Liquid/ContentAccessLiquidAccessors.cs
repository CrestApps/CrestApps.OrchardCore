using CrestApps.OrchardCore.ContentAccessControl.Services;
using Fluid;
using Fluid.Values;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Liquid;

namespace CrestApps.OrchardCore.ContentAccessControl.Liquid;

/// <summary>
/// Replaces the members of Orchard Core's Liquid <c>Content</c> object that load items with no check:
/// <c>Content.ContentItemId[id]</c>, <c>Content.ContentItemVersionId[versionId]</c>, <c>Content.Latest[handle]</c> (the
/// latest version, a draft included) and a handle (<c>Content["alias:about"]</c>, <c>Content["slug:blog/post"]</c>). A
/// restricted item or version the reader may not open comes back empty; other items come back as Orchard Core returns
/// them.
/// </summary>
internal static class ContentAccessLiquidAccessors
{
    /// <summary>
    /// The member that loads a published item by its id.
    /// </summary>
    public const string ContentItemId = "ContentItemId";

    /// <summary>
    /// The member that loads a version by its id.
    /// </summary>
    public const string ContentItemVersionId = "ContentItemVersionId";

    /// <summary>
    /// The member that loads the latest version of an item by its handle.
    /// </summary>
    public const string Latest = "Latest";

    /// <summary>
    /// Registers the members over Orchard Core's, which the last registration replaces.
    /// </summary>
    /// <param name="strategy">The member access strategy of the tenant's templates.</param>
    public static void Register(MemberAccessStrategy strategy)
    {
        strategy.Register<LiquidContentAccessor, LiquidPropertyAccessor>(ContentItemId, (_, context) =>
            new LiquidPropertyAccessor((LiquidTemplateContext)context, ContentItemAsync));
        strategy.Register<LiquidContentAccessor, LiquidPropertyAccessor>(ContentItemVersionId, (_, context) =>
            new LiquidPropertyAccessor((LiquidTemplateContext)context, ContentItemVersionAsync));
        strategy.Register<LiquidContentAccessor, LiquidPropertyAccessor>(Latest, (_, context) =>
            new LiquidPropertyAccessor((LiquidTemplateContext)context, LatestByHandleAsync));

        // Any other member is a handle: Content["alias:about"].
        strategy.Register<LiquidContentAccessor, FluidValue>((_, handle, context) => ByHandleAsync(handle, (LiquidTemplateContext)context));
    }

    /// <summary>
    /// The published item with this id, or nothing when the reader may not open it.
    /// </summary>
    /// <param name="contentItemId">The content item id.</param>
    /// <param name="context">The template context.</param>
    /// <returns>The item, or nil.</returns>
    internal static async Task<FluidValue> ContentItemAsync(string contentItemId, LiquidTemplateContext context)
        => Value(await Items(context).GetAsync(contentItemId), context);

    /// <summary>
    /// The version with this id, or nothing when the reader may not open it.
    /// </summary>
    /// <param name="contentItemVersionId">The content item version id.</param>
    /// <param name="context">The template context.</param>
    /// <returns>The version, or nil.</returns>
    internal static async Task<FluidValue> ContentItemVersionAsync(string contentItemVersionId, LiquidTemplateContext context)
        => Value(await Items(context).GetVersionAsync(contentItemVersionId), context);

    /// <summary>
    /// The published item with this handle, or nothing when there is none or the reader may not open it.
    /// </summary>
    /// <param name="handle">The handle, such as <c>alias:about</c>.</param>
    /// <param name="context">The template context.</param>
    /// <returns>The item, or nil.</returns>
    internal static async Task<FluidValue> ByHandleAsync(string handle, LiquidTemplateContext context)
        => await IdAsync(handle, context) is { } contentItemId ? Value(await Items(context).GetAsync(contentItemId), context) : NilValue.Instance;

    /// <summary>
    /// The latest version of the item with this handle, or nothing when there is none or the reader may not open it.
    /// </summary>
    /// <param name="handle">The handle, such as <c>alias:about</c>.</param>
    /// <param name="context">The template context.</param>
    /// <returns>The version, or nil.</returns>
    internal static async Task<FluidValue> LatestByHandleAsync(string handle, LiquidTemplateContext context)
        => await IdAsync(handle, context) is { } contentItemId ? Value(await Items(context).GetLatestAsync(contentItemId), context) : NilValue.Instance;

    private static Task<string> IdAsync(string handle, LiquidTemplateContext context)
        => context.Services.GetRequiredService<IContentHandleManager>().GetContentItemIdAsync(handle);

    private static ContentAccessReadableItems Items(LiquidTemplateContext context)
        => context.Services.GetRequiredService<ContentAccessReadableItems>();

    private static FluidValue Value(object item, LiquidTemplateContext context)
        => item is null ? NilValue.Instance : FluidValue.Create(item, context.Options);
}
