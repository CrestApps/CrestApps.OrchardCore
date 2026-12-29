using System.Globalization;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.FollowUps;

/// <summary>
/// Keeps the follow-up of a warranty or a software license with its last day: schedules one when the day is set or
/// changed, and cancels it when the day is cleared or the record is no longer in use.
/// </summary>
internal sealed class AssetExpiryScheduler
{
    /// <summary>
    /// The data key of the last day a follow-up is about, as yyyy-MM-dd.
    /// </summary>
    public const string EndDateKey = "EndDate";

    /// <summary>
    /// How many days before the last day the days of the schedule are counted from. A follow-up's steps come after its
    /// start, so a notice before the last day needs a start that is earlier still.
    /// </summary>
    public const int CountedFromDays = 90;

    /// <summary>
    /// The default schedule: 60 days after the start, which is 30 days before the last day.
    /// </summary>
    public static readonly IReadOnlyList<TimeSpan> DefaultOffsets = [TimeSpan.FromDays(60)];

    private readonly IFollowUpService _followUps;
    private readonly SiteCalendar _siteCalendar;

    // Canceling is applied once the save commits, so until then the follow-up still reads as open.
    private readonly HashSet<RecordRef> _canceled = [];

    internal readonly IStringLocalizer S;

    public AssetExpiryScheduler(IFollowUpService followUps, SiteCalendar siteCalendar, IStringLocalizer<AssetExpiryScheduler> stringLocalizer)
    {
        _followUps = followUps;
        _siteCalendar = siteCalendar;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the warranty's last day of an asset in use, or none.
    /// </summary>
    public static DateOnly? EndDateOf(Asset asset)
        => asset.Status == AssetStatus.Retired || asset.LifecycleState is AssetLifecycleState.Retired or AssetLifecycleState.Disposed
            ? null
            : asset.Warranty?.EndDate;

    /// <summary>
    /// Formats a last day the way a follow-up keeps it.
    /// </summary>
    public static string Format(DateOnly date)
        => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// Gets whether a follow-up is about a last day.
    /// </summary>
    public static bool IsAbout(FollowUp followUp, DateOnly date)
        => followUp.Data is { } data && data.TryGetValue(EndDateKey, out var kept) && string.Equals(kept, Format(date), StringComparison.Ordinal);

    /// <summary>
    /// Schedules or cancels the follow-up of a record. Calling it again for the same day changes nothing: a day that was
    /// told is not told again, and a follow-up a person canceled stays canceled.
    /// </summary>
    /// <param name="kind">The follow-up kind.</param>
    /// <param name="subject">The asset or the license.</param>
    /// <param name="endDate">Its last day, or <see langword="null"/> when it has none or is no longer in use.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when a follow-up was scheduled.</returns>
    public async Task<bool> SyncAsync(string kind, RecordRef subject, DateOnly? endDate, CancellationToken cancellationToken = default)
    {
        var latest = (await _followUps.ListBySubjectAsync(subject, cancellationToken))
            .Where(followUp => string.Equals(followUp.Kind, kind, StringComparison.OrdinalIgnoreCase))
            .MaxBy(followUp => followUp.Sequence);
        var isOpen = latest is { IsOpen: true } && !_canceled.Contains(subject);

        if (endDate is { } date)
        {
            if (latest is not null
                && IsAbout(latest, date)
                && (isOpen
                    || latest.State == FollowUpState.Completed
                    || (latest.State == FollowUpState.Canceled && !string.IsNullOrEmpty(latest.StateChangedBy))))
            {
                return false;
            }

            if (date >= await _siteCalendar.GetTodayAsync())
            {
                // Scheduling cancels the open one about the earlier day.
                _canceled.Remove(subject);

                var start = date.AddDays(-CountedFromDays).ToDateTime(TimeOnly.MinValue);

                return await _followUps.ScheduleAsync(new FollowUpRequest
                {
                    Kind = kind,
                    Subject = subject,
                    AnchorUtc = CalendarTime.ToUtc(start, await _siteCalendar.GetTimeZoneIdAsync()),
                    Data = new Dictionary<string, string>
                    {
                        [EndDateKey] = Format(date),
                    },
                }, cancellationToken) is not null;
            }
        }

        if (isOpen)
        {
            _canceled.Add(subject);
            await _followUps.CancelAsync(kind, subject, endDate is null ? S["It has no end date any more, or is no longer in use."] : S["The end date is in the past."], cancellationToken);
        }

        return false;
    }

    /// <summary>
    /// Cancels every follow-up of a deleted record.
    /// </summary>
    /// <param name="subject">The asset or the license.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public Task CancelDeletedAsync(RecordRef subject, CancellationToken cancellationToken = default)
        => _followUps.CancelAllAsync(subject, S["The record was deleted."], cancellationToken);
}
