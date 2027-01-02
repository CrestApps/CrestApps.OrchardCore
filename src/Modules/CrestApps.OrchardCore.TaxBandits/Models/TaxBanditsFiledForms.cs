using CrestApps.OrchardCore.TaxBandits.Services;

namespace CrestApps.OrchardCore.TaxBandits.Models;

/// <summary>
/// Forms TaxBandits filed earlier, which a correction names.
/// </summary>
/// <param name="FormName">The form as TaxBandits names it.</param>
/// <param name="Id">The forms at TaxBandits.</param>
public sealed record TaxBanditsFiledForms(string FormName, TaxBanditsReturnId Id);
