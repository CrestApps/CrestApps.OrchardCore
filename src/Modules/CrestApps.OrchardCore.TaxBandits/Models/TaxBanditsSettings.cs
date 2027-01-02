namespace CrestApps.OrchardCore.TaxBandits.Models;

/// <summary>
/// The site's TaxBandits account. Test submissions go to the sandbox with its own keys, so a return is never filed for
/// real by mistake, nor a test by the live keys.
/// </summary>
public sealed class TaxBanditsSettings
{
    /// <summary>
    /// Gets or sets the keys of the live console, which file returns.
    /// </summary>
    public TaxBanditsKeySet Live { get; set; } = new();

    /// <summary>
    /// Gets or sets the keys of the sandbox console, which take test submissions.
    /// </summary>
    public TaxBanditsKeySet Sandbox { get; set; } = new();
}
