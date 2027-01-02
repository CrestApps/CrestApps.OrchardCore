using CrestApps.OrchardCore.Rates.Models;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Rates.Reports;

/// <summary>
/// A row of the rate card register.
/// </summary>
/// <param name="Card">The card.</param>
/// <param name="Line">The rate, or <see langword="null"/> for the card's default rate.</param>
public sealed record RateCardRegisterRow(RateCard Card, RateLine Line);
