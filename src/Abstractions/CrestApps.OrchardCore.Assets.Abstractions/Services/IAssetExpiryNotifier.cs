using CrestApps.OrchardCore.Assets.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Assets.Services;

/// <summary>
/// Tells people, workflows or other systems that a warranty or a software license is about to end. Each end date is
/// told once: the notices are sent by the expiry notice run, which records the date it told. Register one with
/// <see cref="AssetExpiryNotifierServiceCollectionExtensions.AddAssetExpiryNotifier{TNotifier}"/>.
/// </summary>
public interface IAssetExpiryNotifier
{
    /// <summary>
    /// Tells that an asset's warranty ends soon.
    /// </summary>
    /// <param name="asset">The asset; its warranty's end date is the one told.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task WarrantyExpiringAsync(Asset asset, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells that a software license expires soon.
    /// </summary>
    /// <param name="license">The license; its expiry date is the one told.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task LicenseExpiringAsync(SoftwareLicense license, CancellationToken cancellationToken = default);
}

/// <summary>
/// How far ahead warranty and license expiry notices go out.
/// </summary>
public sealed class AssetExpiryOptions
{
    /// <summary>
    /// Gets or sets how many days before the end date the notice goes out. The default is 30.
    /// </summary>
    public int LeadDays { get; set; } = 30;
}

/// <summary>
/// Registers expiry notifiers.
/// </summary>
public static class AssetExpiryNotifierServiceCollectionExtensions
{
    /// <summary>
    /// Registers a notifier of warranty and license expiries.
    /// </summary>
    /// <typeparam name="TNotifier">The notifier.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAssetExpiryNotifier<TNotifier>(this IServiceCollection services)
        where TNotifier : class, IAssetExpiryNotifier
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAssetExpiryNotifier, TNotifier>());

        return services;
    }
}
