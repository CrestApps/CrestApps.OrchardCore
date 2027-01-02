namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>An invoice line: its source (<c>Kind:Id</c>), project and amount.</summary>
public sealed record KpiInvoiceLine(string Source, string Project, decimal Amount);
