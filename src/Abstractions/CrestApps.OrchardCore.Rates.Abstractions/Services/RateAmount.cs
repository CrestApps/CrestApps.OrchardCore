namespace CrestApps.OrchardCore.Rates.Services;

/// <summary>
/// An amount in a currency.
/// </summary>
/// <param name="Amount">The amount.</param>
/// <param name="Currency">The three-letter currency code.</param>
public sealed record RateAmount(decimal Amount, string Currency);
