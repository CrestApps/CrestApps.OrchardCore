namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>
/// The consumption of an entitlement in its period, in the unit of its kind (minutes for <c>Hours</c>), and the forecast
/// day it runs out, <see langword="null"/> when that isn't before the period ends.
/// </summary>
public sealed record EntitlementConsumptionResult(string Agreement, string Name, string Kind, decimal Allowance, decimal Used, decimal? ConsumptionPercent, int ElapsedDays, DateOnly? ForecastExhaustionDate);
