namespace CrestApps.OrchardCore.TaxBandits;

/// <summary>
/// The names the TaxBandits filing channel uses.
/// </summary>
public static class TaxBanditsConstants
{
    /// <summary>The settings page.</summary>
    public const string SettingsGroupId = "taxbandits";

    /// <summary>The stored name of the file format.</summary>
    public const string FormatName = "TaxBandits94x";

    /// <summary>The stored name of the filing channel.</summary>
    public const string TransportName = "TaxBandits";

    /// <summary>The HTTP client TaxBandits is called with.</summary>
    public const string HttpClientName = "TaxBandits";

    /// <summary>The purpose the keys and PINs are protected for.</summary>
    public const string ProtectionPurpose = "CrestApps.OrchardCore.TaxBandits";
}
