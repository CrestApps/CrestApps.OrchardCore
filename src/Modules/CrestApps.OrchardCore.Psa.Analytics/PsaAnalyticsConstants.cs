namespace CrestApps.OrchardCore.Psa.Analytics;

/// <summary>
/// The names of PSA Analytics.
/// </summary>
public static class PsaAnalyticsConstants
{
    /// <summary>
    /// The feature.
    /// </summary>
    public const string Feature = "CrestApps.OrchardCore.Psa.Analytics";

    /// <summary>
    /// The site settings group of Settings &gt; PSA analytics.
    /// </summary>
    public const string SettingsGroupId = "psa-analytics";

    /// <summary>
    /// The YesSql collection of the KPI snapshots.
    /// </summary>
    public const string CollectionName = "PsaAnalytics";

    /// <summary>
    /// The report category of the KPI reports.
    /// </summary>
    public const string ReportCategory = "PSA";

    /// <summary>
    /// The code of the Time Tracker category whose stages are billable and count toward utilization.
    /// </summary>
    public const string BillableCategoryCode = "BILLABLE";

    /// <summary>
    /// The most rows read from one data set for one computation.
    /// </summary>
    public const int MaxRows = 200_000;

    /// <summary>
    /// The most snapshots read for one trend.
    /// </summary>
    public const int MaxSnapshots = 1_000;
}
