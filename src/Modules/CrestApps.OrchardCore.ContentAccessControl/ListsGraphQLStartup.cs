using CrestApps.OrchardCore.ContentAccessControl.GraphQL;
using CrestApps.OrchardCore.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Lists.GraphQL;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Keeps a list part's GraphQL <c>contentItems</c> field to the items the reader may open, in its query. It replaces the
/// resolver of the field the Lists feature registers, so it runs after the other startups.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Lists, OrchardCoreFeatureIds.ApisGraphQL)]
public sealed class ListsGraphQLStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => ServiceDecorators.Order;

    public override void ConfigureServices(IServiceCollection services)
    {
        ServiceDecorators.Decorate<ListQueryObjectType>(services, (_, inner) =>
        {
            if (inner.GetField(ContentAccessListItemsResolver.FieldName) is { } field)
            {
                field.Resolver = ContentAccessListItemsResolver.Create();
            }

            return inner;
        });
    }
}
