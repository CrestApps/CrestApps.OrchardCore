using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// Writes down what time does to authorizations: those past their last day end, and those nobody signed are closed. No
/// charge depends on it, because an authorization past its last day matches nothing before this runs too.
/// </summary>
public sealed class PaymentAuthorizationMaintenance
{
    private const int BatchSize = 100;
    private const int MaxBatches = 20;

    /// <summary>
    /// How long a request whose link expired is kept open, so staff can send a new link.
    /// </summary>
    internal static readonly TimeSpan KeepUnsigned = TimeSpan.FromDays(30);

    // An answer reaches the authorization right away; one that didn't is picked up here after an hour.
    private static readonly TimeSpan _settle = TimeSpan.FromHours(1);

    private readonly PaymentAuthorizationStore _store;
    private readonly DefaultPaymentAuthorizationService _authorizations;
    private readonly SiteCalendar _calendar;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationMaintenance"/> class.
    /// </summary>
    /// <param name="store">The authorizations.</param>
    /// <param name="authorizations">Changes them.</param>
    /// <param name="calendar">Tells today in the site's time zone.</param>
    /// <param name="clock">The clock.</param>
    public PaymentAuthorizationMaintenance(
        PaymentAuthorizationStore store,
        DefaultPaymentAuthorizationService authorizations,
        SiteCalendar calendar,
        IClock clock)
    {
        _store = store;
        _authorizations = authorizations;
        _calendar = calendar;
        _clock = clock;
    }

    /// <summary>
    /// Runs once.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many authorizations changed.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        var changed = 0;
        var today = await _calendar.GetTodayAsync();

        for (var batch = 0; batch < MaxBatches && !cancellationToken.IsCancellationRequested; batch++)
        {
            var ids = await _store.ListEndedIdsAsync(today, BatchSize, cancellationToken);
            var before = changed;

            foreach (var id in ids)
            {
                changed += await _authorizations.ExpireAsync(id, cancellationToken) ? 1 : 0;
            }

            if (ids.Count < BatchSize || changed == before)
            {
                break;
            }
        }

        var now = DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc);
        var waiting = 0;

        for (var batch = 0; batch < MaxBatches && !cancellationToken.IsCancellationRequested; batch++)
        {
            // Those that still wait stay in the list, so the next page starts after them.
            var ids = await _store.ListWaitingIdsAsync(now - _settle, waiting, BatchSize, cancellationToken);

            foreach (var id in ids)
            {
                if (await _authorizations.ReconcileAsync(id, now - KeepUnsigned, cancellationToken))
                {
                    changed++;
                }
                else
                {
                    waiting++;
                }
            }

            if (ids.Count < BatchSize)
            {
                break;
            }
        }

        return changed;
    }
}
