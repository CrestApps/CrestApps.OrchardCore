using CrestApps.OrchardCore.ContentAccessControl.Services;
using Fluid;
using Fluid.Values;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Liquid;

namespace CrestApps.OrchardCore.ContentAccessControl.Liquid;

/// <summary>
/// Replaces the <c>ContentItemId</c> and <c>ContentItemVersionId</c> members of Orchard Core's Liquid <c>Content</c>
/// object (<c>{{ Content.ContentItemId[id] }}</c>, <c>{{ Content.ContentItemVersionId[versionId] }}</c>), which load an
/// item or any version of it with no check. A restricted item or version the reader may not open comes back empty;
/// other items come back as Orchard Core returns them.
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
    /// Registers the members over Orchard Core's, which the last registration replaces.
    /// </summary>
    /// <param name="strategy">The member access strategy of the tenant's templates.</param>
    public static void Register(MemberAccessStrategy strategy)
    {
        strategy.Register<LiquidContentAccessor, LiquidPropertyAccessor>(ContentItemId, (_, context) =>
            new LiquidPropertyAccessor((LiquidTemplateContext)context, ContentItemAsync));
        strategy.Register<LiquidContentAccessor, LiquidPropertyAccessor>(ContentItemVersionId, (_, context) =>
            new LiquidPropertyAccessor((LiquidTemplateContext)context, ContentItemVersionAsync));
    }

    /// <summary>
    /// The published item with this id, or nothing when the reader may not open it.
    /// </summary>
    /// <param name="contentItemId">The content item id.</param>
    /// <param name="context">The template context.</param>
    /// <returns>The item, or nil.</returns>
    internal static async Task<FluidValue> ContentItemAsync(string contentItemId, LiquidTemplateContext context)
        => Value(await context.Services.GetRequiredService<ContentAccessReadableItems>().GetAsync(contentItemId), context);

    /// <summary>
    /// The version with this id, or nothing when the reader may not open it.
    /// </summary>
    /// <param name="contentItemVersionId">The content item version id.</param>
    /// <param name="context">The template context.</param>
    /// <returns>The version, or nil.</returns>
    internal static async Task<FluidValue> ContentItemVersionAsync(string contentItemVersionId, LiquidTemplateContext context)
        => Value(await context.Services.GetRequiredService<ContentAccessReadableItems>().GetVersionAsync(contentItemVersionId), context);

    private static FluidValue Value(object item, LiquidTemplateContext context)
        => item is null ? NilValue.Instance : FluidValue.Create(item, context.Options);
}
