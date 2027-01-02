using CrestApps.OrchardCore.Assets.Models;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// A row of the software license list.
/// </summary>
public sealed class SoftwareLicenseRow
{
    /// <summary>
    /// Gets or sets the license.
    /// </summary>
    public SoftwareLicense License { get; set; }

    /// <summary>
    /// Gets or sets the name of its account.
    /// </summary>
    public string AccountName { get; set; }

    /// <summary>
    /// Gets or sets today, in the site's time zone.
    /// </summary>
    public DateOnly Today { get; set; }
}
