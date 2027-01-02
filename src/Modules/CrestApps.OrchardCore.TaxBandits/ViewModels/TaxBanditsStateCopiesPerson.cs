namespace CrestApps.OrchardCore.TaxBandits.ViewModels;

/// <summary>
/// A person on a state's copies of Forms W-2 or 1099-NEC, or on its corrections.
/// </summary>
/// <param name="Name">The person's name.</param>
/// <param name="Wages">The state's wages.</param>
/// <param name="Tax">The state's income tax.</param>
/// <param name="WagesBefore">On a correction, the wages filed before.</param>
/// <param name="TaxBefore">On a correction, the income tax filed before.</param>
public sealed record TaxBanditsStateCopiesPerson(string Name, decimal Wages, decimal Tax, decimal WagesBefore = 0, decimal TaxBefore = 0);
