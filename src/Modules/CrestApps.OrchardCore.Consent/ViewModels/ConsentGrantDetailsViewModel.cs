using CrestApps.OrchardCore.Consent.Grants;

namespace CrestApps.OrchardCore.Consent.ViewModels;

/// <summary>
/// The page of one consent.
/// </summary>
public class ConsentGrantDetailsViewModel
{
    /// <summary>
    /// Gets or sets the consent.
    /// </summary>
    public ConsentGrant Grant { get; set; }

    /// <summary>
    /// Gets or sets whether it counts.
    /// </summary>
    public ConsentGrantState State { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the wording is the one that was recorded.
    /// </summary>
    public bool IsIntact { get; set; }

    /// <summary>
    /// Gets or sets the network address the consent came from.
    /// </summary>
    public string NetworkAddress { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who recorded it.
    /// </summary>
    public string AddedByName { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who recorded the withdrawal.
    /// </summary>
    public string RevokedByName { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user may withdraw it.
    /// </summary>
    public bool CanRevoke { get; set; }

    /// <summary>
    /// Gets or sets the page to go back to.
    /// </summary>
    public string ReturnUrl { get; set; }
}
