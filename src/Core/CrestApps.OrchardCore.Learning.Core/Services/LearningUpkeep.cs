using CrestApps.OrchardCore.Learning.Core.Telemetry;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Core.Services;

/// <summary>
/// The timed work of Learning: expires the enrollments whose access ended, tells the observers about the recently
/// expired ones on every run (for <see cref="LearningUpkeepOptions.RecentlyExpiredHours"/>), and tells them once about
/// access that ends soon and about learners who stopped working on a course. Markers on the enrollment keep each of
/// those notices from being raised twice.
/// </summary>
public sealed class LearningUpkeep
{
    /// <summary>
    /// The enrollment property that records the end of access an access-ending notice was raised for.
    /// </summary>
    public const string AccessEndingMarker = "LearningAccessEndingRaised";

    /// <summary>
    /// The enrollment property that records the last activity an inactivity notice was raised for.
    /// </summary>
    public const string InactiveMarker = "LearningInactiveRaised";

    /// <summary>
    /// The enrollment property that records the due date a due-soon notice was raised for.
    /// </summary>
    public const string DueSoonMarker = "LearningDueSoonRaised";

    /// <summary>
    /// The enrollment property that records the due date an overdue notice was raised for.
    /// </summary>
    public const string OverdueMarker = "LearningOverdueRaised";

    private const int PageSize = 100;

    // The most recently expired enrollments a run tells the observers about (pages of PageSize), so a run stays bounded.
    private const int MaxRecentlyExpiredPages = 20;

    private readonly IEnrollmentService _enrollmentService;
    private readonly EnrollmentStore _enrollmentStore;
    private readonly EnrollmentWriteGate _writeGate;
    private readonly IEnumerable<IEnrollmentObserver> _observers;
    private readonly LearningUpkeepOptions _options;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearningUpkeep"/> class.
    /// </summary>
    /// <param name="enrollmentService">The enrollment service.</param>
    /// <param name="enrollmentStore">The enrollment store.</param>
    /// <param name="writeGate">The per-enrollment write lock.</param>
    /// <param name="observers">The enrollment observers.</param>
    /// <param name="options">The upkeep options.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public LearningUpkeep(
        IEnrollmentService enrollmentService,
        EnrollmentStore enrollmentStore,
        EnrollmentWriteGate writeGate,
        IEnumerable<IEnrollmentObserver> observers,
        IOptions<LearningUpkeepOptions> options,
        IClock clock,
        ILogger<LearningUpkeep> logger)
    {
        _enrollmentService = enrollmentService;
        _enrollmentStore = enrollmentStore;
        _writeGate = writeGate;
        _observers = observers;
        _options = options.Value;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Runs the upkeep once.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        using var scope = LearningTelemetry.StartUpkeep();

        try
        {
            await RunCoreAsync(cancellationToken);
            scope.Succeed();
        }
        catch (Exception exception)
        {
            scope.Fail(exception);

            throw;
        }
    }

    private async Task RunCoreAsync(CancellationToken cancellationToken)
    {
        await _enrollmentService.ExpireEndedAsync(cancellationToken);

        var now = _clock.UtcNow;

        // Work can end after access ended (a timed attempt submitted at its deadline), so the observers hear about the
        // recently expired enrollments on every run for a bounded time. Nothing is written here.
        if (_options.RecentlyExpiredHours > 0)
        {
            for (var page = 0; page < MaxRecentlyExpiredPages && !cancellationToken.IsCancellationRequested; page++)
            {
                var expired = await _enrollmentStore.ListExpiredAsync(now.AddHours(-_options.RecentlyExpiredHours), now, page * PageSize, PageSize, cancellationToken);

                foreach (var enrollment in expired)
                {
                    await NotifyAsync(observer => observer.RecentlyExpiredAsync(enrollment, cancellationToken));
                }

                if (expired.Count < PageSize)
                {
                    break;
                }
            }
        }

        if (_options.AccessEndingNoticeDays > 0)
        {
            await RaiseForEachAsync(
                (skip, take) => _enrollmentStore.ListAccessEndingAsync(now, now.AddDays(_options.AccessEndingNoticeDays), skip, take, cancellationToken),
                AccessEndingMarker,
                enrollment => enrollment.AccessEndsUtc,
                (observer, enrollment) => observer.AccessEndingAsync(enrollment, cancellationToken),
                cancellationToken);
        }

        if (_options.DueSoonDays > 0)
        {
            await RaiseForEachAsync(
                (skip, take) => _enrollmentStore.ListDueAsync(now, now.AddDays(_options.DueSoonDays), skip, take, cancellationToken),
                DueSoonMarker,
                enrollment => enrollment.DueUtc,
                (observer, enrollment) => observer.DueSoonAsync(enrollment, cancellationToken),
                cancellationToken);
        }

        await RaiseForEachAsync(
            (skip, take) => _enrollmentStore.ListDueAsync(DateTime.MinValue, now, skip, take, cancellationToken),
            OverdueMarker,
            enrollment => enrollment.DueUtc,
            (observer, enrollment) => observer.OverdueAsync(enrollment, cancellationToken),
            cancellationToken);

        if (_options.InactiveDays > 0)
        {
            await RaiseForEachAsync(
                (skip, take) => _enrollmentStore.ListInactiveAsync(now.AddDays(-_options.InactiveDays), skip, take, cancellationToken),
                InactiveMarker,
                enrollment => enrollment.LastActivityUtc ?? enrollment.CreatedUtc,
                (observer, enrollment) => observer.InactiveAsync(enrollment, cancellationToken),
                cancellationToken);
        }
    }

    // Enrollments whose notice was raised stay on the list (an overdue course stays overdue), so the list is read to its
    // end: a first page full of them must not keep the others from ever being told. The order of the list doesn't depend
    // on what is saved here.
    private async Task RaiseForEachAsync(
        Func<int, int, Task<IReadOnlyList<Enrollment>>> list,
        string markerName,
        Func<Enrollment, DateTime?> dateOf,
        Func<IEnrollmentObserver, Enrollment, Task> notify,
        CancellationToken cancellationToken)
    {
        var due = new List<string>();

        for (var skip = 0; !cancellationToken.IsCancellationRequested; skip += PageSize)
        {
            var page = await list(skip, PageSize);

            due.AddRange(page.Where(enrollment => !IsRaised(enrollment, markerName, Format(dateOf(enrollment)))).Select(enrollment => enrollment.ItemId));

            if (page.Count < PageSize)
            {
                break;
            }
        }

        foreach (var enrollmentId in due)
        {
            await RaiseOnceAsync(enrollmentId, markerName, enrollment => Format(dateOf(enrollment)), notify, cancellationToken);
        }
    }

    private static bool IsRaised(Enrollment enrollment, string markerName, string marker)
        => string.Equals(enrollment.Properties.TryGetValue(markerName, out var raised) ? raised?.ToString() : null, marker, StringComparison.Ordinal);

    // Each notice is raised under the enrollment's own lock on a fresh read, so it never overwrites a change a learner or
    // an administrator made meanwhile; the marker is committed before the observers hear of it. A busy enrollment is left
    // for the next run.
    private Task<bool> RaiseOnceAsync(string enrollmentId, string markerName, Func<Enrollment, string> markerOf, Func<IEnrollmentObserver, Enrollment, Task> notify, CancellationToken cancellationToken)
        => _writeGate.RunAsync(
            enrollmentId,
            async notifications =>
            {
                var enrollment = await _enrollmentStore.FindFreshAsync(enrollmentId, cancellationToken);

                if (enrollment is null)
                {
                    return false;
                }

                var marker = markerOf(enrollment);

                if (IsRaised(enrollment, markerName, marker))
                {
                    return false;
                }

                enrollment.Properties[markerName] = marker;
                await _enrollmentStore.SaveAsync(enrollment, cancellationToken);
                notifications.Add(() => NotifyAsync(observer => notify(observer, enrollment)));

                return true;
            },
            () => false,
            cancellationToken);

    private static string Format(DateTime? value)
        => EnrollmentNoticeMarkers.Format(value);

    private async Task NotifyAsync(Func<IEnrollmentObserver, Task> notify)
    {
        foreach (var observer in _observers)
        {
            try
            {
                await notify(observer);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "An enrollment observer {Observer} failed.", observer.GetType().Name);
            }
        }
    }
}
