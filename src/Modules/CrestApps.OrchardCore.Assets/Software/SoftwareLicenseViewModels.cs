using CrestApps.OrchardCore.Assets.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;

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

    /// <summary>
    /// Gets or sets how many days ahead an expiry is shown as soon.
    /// </summary>
    public int LeadDays { get; set; }
}

/// <summary>
/// The software license list.
/// </summary>
public class SoftwareLicensesListViewModel
{
    /// <summary>
    /// Gets or sets the search text.
    /// </summary>
    public string Q { get; set; }

    /// <summary>
    /// Gets or sets the account filter, as a party reference.
    /// </summary>
    public string Account { get; set; }

    /// <summary>
    /// Gets or sets the list.
    /// </summary>
    [BindNever]
    public AdminListContext List { get; set; }
}

/// <summary>
/// The software license editor.
/// </summary>
public class SoftwareLicenseEditViewModel
{
    /// <summary>
    /// Gets or sets the number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the product.
    /// </summary>
    public string Product { get; set; }

    /// <summary>
    /// Gets or sets the version.
    /// </summary>
    public string Version { get; set; }

    /// <summary>
    /// Gets or sets the publisher.
    /// </summary>
    public string Publisher { get; set; }

    /// <summary>
    /// Gets or sets the order or contract reference.
    /// </summary>
    public string Reference { get; set; }

    /// <summary>
    /// Gets or sets the seats.
    /// </summary>
    public int Seats { get; set; }

    /// <summary>
    /// Gets or sets the last valid day.
    /// </summary>
    public DateOnly? ExpiresOn { get; set; }

    /// <summary>
    /// Gets or sets the notes.
    /// </summary>
    public string Notes { get; set; }

    /// <summary>
    /// Gets or sets the account, as a party reference (<c>Account:id</c>).
    /// </summary>
    public string Account { get; set; }

    /// <summary>
    /// Gets or sets the assets it is installed on.
    /// </summary>
    public List<string> AssetIds { get; set; } = [];
}

/// <summary>
/// The Software Licenses card of an asset's page.
/// </summary>
public class AssetSoftwareLicensesViewModel
{
    /// <summary>
    /// Gets or sets the licenses installed on the asset.
    /// </summary>
    public IReadOnlyList<SoftwareLicense> Licenses { get; set; } = [];

    /// <summary>
    /// Gets or sets today, in the site's time zone.
    /// </summary>
    public DateOnly Today { get; set; }
}
