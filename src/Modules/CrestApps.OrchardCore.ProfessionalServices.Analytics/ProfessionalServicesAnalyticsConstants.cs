namespace CrestApps.OrchardCore.ProfessionalServices.Analytics;

/// <summary>
/// The names of Professional Services Analytics.
/// </summary>
public static class ProfessionalServicesAnalyticsConstants
{
    /// <summary>
    /// The feature.
    /// </summary>
    public const string Feature = "CrestApps.OrchardCore.ProfessionalServices.Analytics";

    /// <summary>
    /// The site settings group of Settings &gt; Professional services analytics.
    /// </summary>
    public const string SettingsGroupId = "professional-services-analytics";

    /// <summary>
    /// The YesSql collection of the KPI snapshots.
    /// </summary>
    public const string CollectionName = "ProfessionalServices";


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
