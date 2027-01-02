namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>An invoice.</summary>
public sealed record KpiInvoice(string Id, string Account, DateOnly IssueDate, DateOnly DueDate, IReadOnlyList<KpiInvoiceLine> Lines, IReadOnlyList<KpiPayment> Payments);
