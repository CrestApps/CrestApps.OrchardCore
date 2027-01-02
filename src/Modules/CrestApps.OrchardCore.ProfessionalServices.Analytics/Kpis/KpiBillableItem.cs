namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>An approved billable item and the invoice it was posted to, if any.</summary>
public sealed record KpiBillableItem(string Id, string Source, string Account, decimal Amount, DateOnly ApprovedDate, string Invoice);
