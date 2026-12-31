namespace CrestApps.OrchardCore.TaxBandits.Models;

/// <summary>
/// Whose PIN signs an employer's returns.
/// </summary>
public enum TaxBanditsSignatureMethod
{
    /// <summary>The employer's own ten-digit online signature PIN of the Internal Revenue Service.</summary>
    OnlineSignaturePin,

    /// <summary>The five-digit PIN of the reporting agent that files for the employer under Form 8655.</summary>
    ReportingAgent,
}
