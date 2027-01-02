namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>A bucket of counts, with an amount where the bucket holds money.</summary>
public sealed record KpiBucket(string Bucket, int Count, decimal Amount);
