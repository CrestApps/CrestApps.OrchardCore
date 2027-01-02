namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>A payment applied to an invoice.</summary>
public sealed record KpiPayment(DateOnly Date, decimal Amount);
