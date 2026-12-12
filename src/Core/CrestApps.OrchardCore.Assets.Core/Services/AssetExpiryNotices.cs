using CrestApps.OrchardCore.Assets.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Assets.Core.Services;

/// <summary>
/// Sends the warranty and software license expiry notices that are due: once for each end date, within the lead days
/// of <see cref="AssetExpiryOptions"/>. The date told is recorded on the asset or license in the same unit of work, so a
/// second run, a restart or a second node sends nothing more; a renewed date is told again.
/// </summary>
public sealed class AssetExpiryNotices
{
    private readonly AssetStore _assets;
    private readonly IServiceProvider _serviceProvider;
    private readonly IEnumerable<IAssetExpiryNotifier> _notifiers;
    private readonly AssetExpiryOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="AssetExpiryNotices"/> class.
    /// </summary>
    /// <param name="assets">The asset store.</param>
    /// <param name="serviceProvider">The services, for the software licenses when that feature is on.</param>
    /// <param name="notifiers">The notifiers.</param>
    /// <param name="options">The lead days.</param>
    public AssetExpiryNotices(
        AssetStore assets,
        IServiceProvider serviceProvider,
        IEnumerable<IAssetExpiryNotifier> notifiers,
        IOptions<AssetExpiryOptions> options)
    {
        _assets = assets;
        _serviceProvider = serviceProvider;
        _notifiers = notifiers;
        _options = options.Value;
    }

    /// <summary>
    /// Sends the notices due on a day.
    /// </summary>
    /// <param name="today">The day, in the site's time zone.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many warranties and licenses were told.</returns>
    public async Task<int> SendDueAsync(DateOnly today, CancellationToken cancellationToken = default)
    {
        var until = today.AddDays(Math.Max(0, _options.LeadDays));
        var sent = 0;

        foreach (var asset in await _assets.ListWarrantiesEndingAsync(today, until, cancellationToken))
        {
            if (asset.Warranty?.EndDate is not { } end || asset.WarrantyNoticeSentFor == end)
            {
                continue;
            }

            foreach (var notifier in _notifiers)
            {
                await notifier.WarrantyExpiringAsync(asset, cancellationToken);
            }

            asset.WarrantyNoticeSentFor = end;
            await _assets.UpdateAsync(asset, cancellationToken);
            sent++;
        }

        if (_serviceProvider.GetService<SoftwareLicenseStore>() is { } licenses)
        {
            foreach (var license in await licenses.ListExpiringAsync(today, until, cancellationToken))
            {
                if (license.ExpiresOn is not { } expires || license.ExpiryNoticeSentFor == expires)
                {
                    continue;
                }

                foreach (var notifier in _notifiers)
                {
                    await notifier.LicenseExpiringAsync(license, cancellationToken);
                }

                license.ExpiryNoticeSentFor = expires;
                await licenses.UpdateAsync(license, cancellationToken);
                sent++;
            }
        }

        return sent;
    }
}
