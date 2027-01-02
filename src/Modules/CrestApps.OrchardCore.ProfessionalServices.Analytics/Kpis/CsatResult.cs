namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>CSAT: the average rating and the response rate.</summary>
public sealed record CsatResult(int SurveysSent, int Responses, decimal? AverageRating, decimal? ResponseRatePercent);
