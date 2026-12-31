using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Reads an employer's <see cref="TaxBanditsEmployerSettings"/>.
/// </summary>
internal static class TaxBanditsEmployerSettingsExtensions
{
    public static TaxBanditsEmployerSettings GetTaxBanditsSettings(this Employer employer)
        => employer is not null && employer.TryGet<TaxBanditsEmployerSettings>(out var settings) && settings is not null ? settings : new TaxBanditsEmployerSettings();
}
