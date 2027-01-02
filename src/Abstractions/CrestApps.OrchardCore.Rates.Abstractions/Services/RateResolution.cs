namespace CrestApps.OrchardCore.Rates.Services;

/// <summary>
/// The rates of a piece of work, or why there is none.
/// </summary>
public sealed class RateResolution
{
    /// <summary>
    /// Gets or sets why no rate was found: one of <see cref="RatesConstants.Errors"/>, or <see langword="null"/>.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Gets whether a bill rate was found.
    /// </summary>
    public bool Succeeded => Error is null;

    /// <summary>
    /// Gets or sets the local date the work was priced on.
    /// </summary>
    public DateOnly WorkDate { get; set; }

    /// <summary>
    /// Gets or sets whether the stage is billed. A stage that isn't bills zero.
    /// </summary>
    public bool Billable { get; set; } = true;

    /// <summary>
    /// Gets or sets the bill rate of an hour, rounded once to the currency's precision.
    /// </summary>
    public RateAmount BillRate { get; set; }

    /// <summary>
    /// Gets or sets what decided the rate: one of <see cref="RatesConstants.SourceKinds"/>.
    /// </summary>
    public string SourceKind { get; set; } = RatesConstants.SourceKinds.None;

    /// <summary>
    /// Gets or sets the card whose line or default rate decided, or <see langword="null"/>.
    /// </summary>
    public string SourceCardId { get; set; }

    /// <summary>
    /// Gets or sets the card a multiplier's role rate came from, when a multiplier decided.
    /// </summary>
    public string BaseCardId { get; set; }

    /// <summary>
    /// Gets or sets the multiplier applied, when one decided.
    /// </summary>
    public decimal? Multiplier { get; set; }

    /// <summary>
    /// Gets or sets the rate before conversion, in the card's or override's currency, when it was converted.
    /// </summary>
    public RateAmount Unconverted { get; set; }

    /// <summary>
    /// Gets or sets the exchange rate used, when the rate was converted.
    /// </summary>
    public decimal? ExchangeRate { get; set; }

    /// <summary>
    /// Gets or sets the cost of the person's hour, in the bill rate's currency when it could be converted, else in the
    /// pay's own. Only for callers with <c>ViewCostRates</c>.
    /// </summary>
    public RateAmount CostRate { get; set; }

    /// <summary>
    /// Returns the result without the cost, for callers without <c>ViewCostRates</c>.
    /// </summary>
    /// <returns>A copy without <see cref="CostRate"/>.</returns>
    public RateResolution WithoutCost()
    {
        var copy = (RateResolution)MemberwiseClone();

        copy.CostRate = null;

        return copy;
    }
}
