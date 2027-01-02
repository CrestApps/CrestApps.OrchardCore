using CrestApps.OrchardCore.ContentAccessControl.GraphQL;
using CrestApps.OrchardCore.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentFields.GraphQL;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Keeps a content picker field's GraphQL <c>contentItems</c> and <c>contentItemIds</c> to the items the reader may open.
/// It wraps the fields the Content Fields feature registers, so it runs after the other startups.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.ContentFields, OrchardCoreFeatureIds.ApisGraphQL)]
public sealed class ContentFieldsGraphQLStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => ServiceDecorators.Order;

    public override void ConfigureServices(IServiceCollection services)
    {
        ServiceDecorators.Decorate<ContentPickerFieldQueryObjectType>(services, (_, inner) =>
        {
            foreach (var name in RestrictedContentPickerFieldResolver.FieldNames)
            {
                if (inner.GetField(name) is { Resolver: { } resolver } field && resolver is not RestrictedContentPickerFieldResolver)
                {
                    field.Resolver = new RestrictedContentPickerFieldResolver(resolver);
                }
            }

            return inner;
        });
    }
}
