using CrestApps.OrchardCore.SiteLimits.Core.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.SiteLimits.Services;

/// <summary>
/// Counts the accounts that can open the admin.
/// </summary>
public sealed class StaffUsageMeter : ISiteUsageMeter
{
    private readonly StaffAccounts _staff;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StaffUsageMeter"/> class.
    /// </summary>
    /// <param name="staff">The staff accounts.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public StaffUsageMeter(StaffAccounts staff, IStringLocalizer<StaffUsageMeter> stringLocalizer)
    {
        _staff = staff;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Kind
        => SiteLimitKinds.Staff;

    /// <inheritdoc/>
    public LocalizedString DisplayName
        => S["Staff accounts"];

    /// <inheritdoc/>
    public LocalizedString Description
        => S["Enabled accounts with a role that opens the admin. At the limit, no other account can get such a role."];

    /// <inheritdoc/>
    public async Task<long> MeasureAsync(CancellationToken cancellationToken = default)
        => await _staff.CountAsync(cancellationToken);
}
