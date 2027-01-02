namespace CrestApps.OrchardCore.Rates.Core.Services;

/// <summary>
/// Looks up what one unit of a currency was worth in another on a day, or <see langword="null"/> when unknown.
/// </summary>
/// <param name="from">The currency of the amount.</param>
/// <param name="to">The currency wanted.</param>
/// <param name="date">The work date.</param>
/// <returns>The rate.</returns>
public delegate ValueTask<decimal?> ExchangeRateLookup(string from, string to, DateOnly date);
