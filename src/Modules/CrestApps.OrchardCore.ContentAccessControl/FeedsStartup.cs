using CrestApps.OrchardCore.ContentAccessControl.Feeds;
using CrestApps.OrchardCore.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Feeds;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Takes restricted content items out of RSS feeds for readers outside their roles. It wraps the feed item builder the
/// Contents feature registers, so it runs after the other startups.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Feeds)]
public sealed class FeedsStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => ServiceDecorators.Order;

    public override void ConfigureServices(IServiceCollection services)
    {
        ServiceDecorators.Decorate<IFeedItemBuilder>(services, (serviceProvider, inner) => new RestrictedContentFeedItemBuilder(
            inner,
            serviceProvider.GetRequiredService<IContentManager>(),
            serviceProvider.GetRequiredService<IAuthorizationService>(),
            serviceProvider.GetRequiredService<IHttpContextAccessor>()));
    }
}
