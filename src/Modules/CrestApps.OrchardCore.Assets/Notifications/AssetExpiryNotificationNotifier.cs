using System.Globalization;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using YesSql.Services;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Notifications;

/// <summary>
/// Tells the people who manage assets, through Notifications, that a warranty or a software license ends soon: the
/// administrators and the users of the roles that grant Manage assets.
/// </summary>
internal sealed class AssetExpiryNotificationNotifier : IAssetExpiryNotifier
{
    private const int MaxRecipients = 100;

    private readonly ISession _session;
    private readonly IRoleService _roleService;
    private readonly INotificationService _notificationService;

    private IReadOnlyList<User> _recipients;

    internal readonly IStringLocalizer S;

    public AssetExpiryNotificationNotifier(ISession session, IRoleService roleService, INotificationService notificationService, IStringLocalizer<AssetExpiryNotificationNotifier> stringLocalizer)
    {
        _session = session;
        _roleService = roleService;
        _notificationService = notificationService;
        S = stringLocalizer;
    }

    public async Task WarrantyExpiringAsync(Asset asset, CancellationToken cancellationToken = default)
    {
        var end = asset.Warranty?.EndDate?.ToString("d", CultureInfo.CurrentCulture);

        await SendAsync(new NotificationMessage
        {
            Subject = S["Warranty ends soon: {0}", asset.Name],
            Summary = S["The warranty of {0} ends on {1}.", asset.Name, end],
            TextBody = S["The warranty of {0} ({1}) ends on {2}. Renew it, or plan for repairs outside the warranty, under Assets.", asset.Name, asset.Number, end],
        }, cancellationToken);
    }

    public async Task LicenseExpiringAsync(SoftwareLicense license, CancellationToken cancellationToken = default)
    {
        var expires = license.ExpiresOn?.ToString("d", CultureInfo.CurrentCulture);

        await SendAsync(new NotificationMessage
        {
            Subject = S["Software license expires soon: {0}", license.Product],
            Summary = S["{0} ({1}) expires on {2}.", license.Product, license.Number, expires],
            TextBody = S["The software license {0} for {1} expires on {2}. It is installed on {3} assets. Renew it under 'Assets' > 'Software licenses'.", license.Number, license.Product, expires, license.AssetIds?.Count ?? 0],
        }, cancellationToken);
    }

    private async Task SendAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        foreach (var user in await GetRecipientsAsync(cancellationToken))
        {
            await _notificationService.SendAsync(user, message, cancellationToken);
        }
    }

    private async Task<IReadOnlyList<User>> GetRecipientsAsync(CancellationToken cancellationToken)
    {
        if (_recipients is not null)
        {
            return _recipients;
        }

        var roles = new List<string> { OrchardCoreConstants.Roles.Administrator };

        foreach (var role in await _roleService.GetRolesAsync())
        {
            if (role is Role editable && editable.RoleClaims?.Any(claim => claim.ClaimType == Permission.ClaimType && claim.ClaimValue == AssetsPermissions.ManageAssets.Name) == true)
            {
                roles.Add(role.RoleName);
            }
        }

        var names = roles.Select(role => role.ToUpperInvariant()).Distinct(StringComparer.Ordinal).ToArray();

        _recipients = [.. await _session.Query<User>()
            .With<UserByRoleNameIndex>(index => index.RoleName.IsIn(names))
            .With<UserIndex>(index => index.IsEnabled)
            .Take(MaxRecipients)
            .ListAsync(cancellationToken)];

        return _recipients;
    }
}
