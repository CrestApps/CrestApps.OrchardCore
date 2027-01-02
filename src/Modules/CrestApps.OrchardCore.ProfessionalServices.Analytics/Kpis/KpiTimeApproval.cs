namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>An expected time approval.</summary>
public sealed record KpiTimeApproval(string Staff, DateOnly PeriodStart, DateOnly PeriodEnd, DateOnly DueDate, DateOnly? SubmittedDate);
