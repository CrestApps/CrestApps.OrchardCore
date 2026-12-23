namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// The limits of the ACH network the site keeps to, under Settings, Banking. The network changes them from time to time:
/// check them with the bank.
/// </summary>
public sealed class AchOriginationSettings
{
    /// <summary>
    /// The most one same-day entry may carry, in United States dollars.
    /// </summary>
    public const decimal DefaultSameDayEntryLimit = 1_000_000m;

    /// <summary>
    /// The banking days within which a notice of change is applied.
    /// </summary>
    public const int DefaultNoticeWindowDays = 6;

    /// <summary>
    /// Gets or sets the most one same-day entry may carry, in United States dollars.
    /// </summary>
    public decimal SameDayEntryLimit { get; set; } = DefaultSameDayEntryLimit;

    /// <summary>
    /// Gets or sets the banking days within which a notice of change is applied.
    /// </summary>
    public int NoticeWindowDays { get; set; } = DefaultNoticeWindowDays;
}
