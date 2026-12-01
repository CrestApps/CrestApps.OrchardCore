using CrestApps.OrchardCore.ContentAccessControl.GraphQL;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Lists.GraphQL;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Leaves out of a list part's GraphQL <c>contentItems</c> field the items the reader may not view. It wraps the field
/// the Lists feature registers, so it runs after the other startups.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Lists, OrchardCoreFeatureIds.ApisGraphQL)]
public sealed class ListsGraphQLStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => ContentAccessDecorators.Order;

    public override void ConfigureServices(IServiceCollection services)
    {
        ContentAccessDecorators.Decorate<ListQueryObjectType>(services, (_, inner) =>
        {
            if (inner.GetField(RestrictedListItemsFieldResolver.FieldName) is { Resolver: { } resolver } field && resolver is not RestrictedListItemsFieldResolver)
            {
                field.Resolver = new RestrictedListItemsFieldResolver(resolver);
            }

            return inner;
        });
    }
}
