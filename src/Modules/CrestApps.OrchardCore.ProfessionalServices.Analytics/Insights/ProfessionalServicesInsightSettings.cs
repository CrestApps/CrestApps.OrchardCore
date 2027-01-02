namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;

/// <summary>
/// The thresholds of the insight cards, kept in the site settings (Settings &gt; Professional services analytics, and the
/// <c>ProfessionalServicesInsightSettings</c> property of the <c>Settings</c> recipe step). Every value is brought into its range when it
/// is read, so a value a recipe imports can't break the detection.
/// </summary>
public sealed class ProfessionalServicesInsightSettings
{
    /// <summary>
    /// Gets or sets whether the nightly detection runs.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the latest days whose tickets are compared, 1 to 31.
    /// </summary>
    public int VolumeWindowDays { get; set; } = 7;

    /// <summary>
    /// Gets or sets how many earlier windows of the same length make the usual volume, 2 to 26.
    /// </summary>
    public int VolumeBaselineWindows { get; set; } = 8;

    /// <summary>
    /// Gets or sets the fewest tickets in the latest days for a spike, at least 1.
    /// </summary>
    public int VolumeMinimumTickets { get; set; } = 10;

    /// <summary>
    /// Gets or sets how many standard deviations over the usual volume a spike is, 0 to 10.
    /// </summary>
    public decimal VolumeStandardDeviations { get; set; } = 2m;

    /// <summary>
    /// Gets or sets the least increase over the usual volume for a spike, in percent, 0 to 1,000.
    /// </summary>
    public decimal VolumeMinimumIncreasePercent { get; set; } = 50m;

    /// <summary>
    /// Gets or sets the days before its last day an agreement with no renewal is at risk, 0 (never) to 365.
    /// </summary>
    public int EndingWithinDays { get; set; } = 60;

    /// <summary>
    /// Gets or sets the least share of an entitlement used for a burn warning, in percent, 0 to 100.
    /// </summary>
    public decimal BurnMinimumUsedPercent { get; set; } = 50m;

    /// <summary>
    /// Gets or sets how many points the share used must be ahead of the share of the period gone, 1 to 100.
    /// </summary>
    public decimal BurnLeadPoints { get; set; } = 25m;

    /// <summary>
    /// Gets or sets the latest days an agreement's margin is measured over, 7 to 366.
    /// </summary>
    public int MarginDays { get; set; } = 90;

    /// <summary>
    /// Gets or sets the margin under which an agreement is at risk, in percent, -100 to 100.
    /// </summary>
    public decimal MinimumMarginPercent { get; set; } = 20m;

    /// <summary>
    /// Gets or sets the latest days whose tickets are checked for service level breaches, 1 to 366.
    /// </summary>
    public int SlaBreachDays { get; set; } = 30;

    /// <summary>
    /// Gets or sets the fewest tickets with a breach for an agreement to be at risk, 0 (never) to 1,000.
    /// </summary>
    public int SlaBreachMinimum { get; set; } = 3;

    /// <summary>
    /// Returns a copy with every value in its range.
    /// </summary>
    /// <returns>The settings to use.</returns>
    public ProfessionalServicesInsightSettings Normalized()
        => new()
        {
            Enabled = Enabled,
            VolumeWindowDays = Math.Clamp(VolumeWindowDays, 1, 31),
            VolumeBaselineWindows = Math.Clamp(VolumeBaselineWindows, 2, 26),
            VolumeMinimumTickets = Math.Max(VolumeMinimumTickets, 1),
            VolumeStandardDeviations = Math.Clamp(VolumeStandardDeviations, 0m, 10m),
            VolumeMinimumIncreasePercent = Math.Clamp(VolumeMinimumIncreasePercent, 0m, 1_000m),
            EndingWithinDays = Math.Clamp(EndingWithinDays, 0, 365),
            BurnMinimumUsedPercent = Math.Clamp(BurnMinimumUsedPercent, 0m, 100m),
            BurnLeadPoints = Math.Clamp(BurnLeadPoints, 1m, 100m),
            MarginDays = Math.Clamp(MarginDays, 7, 366),
            MinimumMarginPercent = Math.Clamp(MinimumMarginPercent, -100m, 100m),
            SlaBreachDays = Math.Clamp(SlaBreachDays, 1, 366),
            SlaBreachMinimum = Math.Clamp(SlaBreachMinimum, 0, 1_000),
        };
}
