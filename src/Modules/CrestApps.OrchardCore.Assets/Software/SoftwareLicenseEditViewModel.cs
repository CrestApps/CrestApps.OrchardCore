namespace CrestApps.OrchardCore.Assets.Software;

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
