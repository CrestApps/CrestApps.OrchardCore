using System.Globalization;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Assets.FollowUps;

/// <summary>
/// Tells the people who manage assets that an asset's warranty ends soon.
/// </summary>
internal sealed class AssetWarrantyFollowUpHandler : IFollowUpKindHandler
{
    private readonly AssetStore _assets;
    private readonly SiteCalendar _siteCalendar;
    private readonly AssetExpiryAnnouncer _announcer;

    internal readonly IStringLocalizer S;

    public AssetWarrantyFollowUpHandler(AssetStore assets, SiteCalendar siteCalendar, AssetExpiryAnnouncer announcer, IStringLocalizer<AssetWarrantyFollowUpHandler> stringLocalizer)
    {
        _assets = assets;
        _siteCalendar = siteCalendar;
        _announcer = announcer;
        S = stringLocalizer;
    }

    public async Task<FollowUpStepResult> SendAsync(FollowUpStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (await _assets.FindByIdAsync(context.FollowUp.Subject.Id, cancellationToken) is not { } asset)
        {
            return FollowUpStepResult.Stop(S["The asset was deleted."]);
        }

        if (AssetExpiryScheduler.EndDateOf(asset) is not { } endDate)
        {
            return FollowUpStepResult.Stop(S["The asset has no warranty any more, or is retired."]);
        }

        if (!AssetExpiryScheduler.IsAbout(context.FollowUp, endDate))
        {
            return FollowUpStepResult.Stop(S["The warranty's end date changed."]);
        }

        if (endDate < await _siteCalendar.GetTodayAsync())
        {
            return FollowUpStepResult.Stop(S["The warranty already ended."]);
        }

        var end = endDate.ToString("d", CultureInfo.CurrentCulture);

        return await _announcer.AnnounceAsync(
            context.FollowUp,
            (
                S["Warranty ends soon: {0}", asset.Name],
                S["The warranty of {0} ends on {1}.", asset.Name, end],
                S["The warranty of {0} ({1}) ends on {2}. Renew it, or plan for repairs outside the warranty, under Assets.", asset.Name, asset.Number, end]),
            observer => observer.WarrantyEndingAsync(asset, cancellationToken),
            cancellationToken);
    }
}

/// <summary>
/// Tells the people who manage assets that a software license expires soon.
/// </summary>
internal sealed class SoftwareLicenseFollowUpHandler : IFollowUpKindHandler
{
    private readonly SoftwareLicenseStore _licenses;
    private readonly SiteCalendar _siteCalendar;
    private readonly AssetExpiryAnnouncer _announcer;

    internal readonly IStringLocalizer S;

    public SoftwareLicenseFollowUpHandler(SoftwareLicenseStore licenses, SiteCalendar siteCalendar, AssetExpiryAnnouncer announcer, IStringLocalizer<SoftwareLicenseFollowUpHandler> stringLocalizer)
    {
        _licenses = licenses;
        _siteCalendar = siteCalendar;
        _announcer = announcer;
        S = stringLocalizer;
    }

    public async Task<FollowUpStepResult> SendAsync(FollowUpStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (await _licenses.FindByIdAsync(context.FollowUp.Subject.Id, cancellationToken) is not { } license)
        {
            return FollowUpStepResult.Stop(S["The software license was deleted."]);
        }

        if (license.ExpiresOn is not { } expiresOn || !AssetExpiryScheduler.IsAbout(context.FollowUp, expiresOn))
        {
            return FollowUpStepResult.Stop(S["The license's expiry date changed."]);
        }

        if (expiresOn < await _siteCalendar.GetTodayAsync())
        {
            return FollowUpStepResult.Stop(S["The license already expired."]);
        }

        var expires = expiresOn.ToString("d", CultureInfo.CurrentCulture);

        return await _announcer.AnnounceAsync(
            context.FollowUp,
            (
                S["Software license expires soon: {0}", license.Product],
                S["{0} ({1}) expires on {2}.", license.Product, license.Number, expires],
                S["The software license {0} for {1} expires on {2}. It is installed on {3} assets. Renew it under 'Assets' > 'Software licenses'.", license.Number, license.Product, expires, license.AssetIds?.Count ?? 0]),
            observer => observer.LicenseExpiringAsync(license, cancellationToken),
            cancellationToken);
    }
}
