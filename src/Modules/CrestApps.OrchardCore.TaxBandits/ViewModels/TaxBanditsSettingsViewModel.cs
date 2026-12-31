namespace CrestApps.OrchardCore.TaxBandits.ViewModels;

/// <summary>
/// The TaxBandits settings page.
/// </summary>
public class TaxBanditsSettingsViewModel
{
    /// <summary>Gets or sets the keys of the live console.</summary>
    public TaxBanditsKeySetViewModel Live { get; set; } = new();

    /// <summary>Gets or sets the keys of the sandbox console.</summary>
    public TaxBanditsKeySetViewModel Sandbox { get; set; } = new();
}
