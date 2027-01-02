using CrestApps.OrchardCore.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Assets.FollowUps;

/// <summary>
/// Registers what the warranty and software license follow-ups share.
/// </summary>
internal static class AssetExpiryFollowUpsServiceCollectionExtensions
{
    public static IServiceCollection AddAssetExpiryFollowUps(this IServiceCollection services)
    {
        services.TryAddScoped<SiteCalendar>();
        services.TryAddScoped<AssetExpiryScheduler>();
        services.AddLazy<AssetExpiryScheduler>();
        services.TryAddScoped<AssetExpiryAnnouncer>();

        return services;
    }
}
