using CrestApps.Core.Support;
using CrestApps.OrchardCore.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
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

    private readonly SiteCalendar _calendar;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationMaintenance"/> class.
    /// </summary>
    /// <param name="calendar">Tells today in the site's time zone.</param>
    /// <param name="scopeFactory">Makes the scopes outside a shell scope.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public PaymentAuthorizationMaintenance(
        SiteCalendar calendar,
        IServiceScopeFactory scopeFactory,
        IClock clock,
        ILogger<PaymentAuthorizationMaintenance> logger)
    {
        _calendar = calendar;
        _scopeFactory = scopeFactory;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Runs once. Each authorization is changed in a scope of its own, so one that fails is logged and tried again next
    /// time, and never holds up or undoes the others.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many authorizations changed.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        var today = await _calendar.GetTodayAsync();
        var now = DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc);

        var ended = await RunAllAsync(
            (store, skip) => store.ListEndedIdsAsync(today, skip, BatchSize, cancellationToken),
            (authorizations, id) => authorizations.ExpireAsync(id, cancellationToken),
            cancellationToken);
        var answered = await RunAllAsync(
            (store, skip) => store.ListWaitingIdsAsync(now - _settle, skip, BatchSize, cancellationToken),
            (authorizations, id) => authorizations.ReconcileAsync(id, now - KeepUnsigned, cancellationToken),
            cancellationToken);

        return ended + answered;
    }

    private async Task<int> RunAllAsync(
        Func<PaymentAuthorizationStore, int, Task<IReadOnlyList<string>>> list,
        Func<DefaultPaymentAuthorizationService, string, Task<bool>> change,
        CancellationToken cancellationToken)
    {
        var changed = 0;
        var left = 0;

        for (var batch = 0; batch < MaxBatches && !cancellationToken.IsCancellationRequested; batch++)
        {
            IReadOnlyList<string> ids = [];

            // Those that didn't change stay in the list, so the next page starts after them.
            await InScopeAsync(async services => ids = await list(services.GetRequiredService<PaymentAuthorizationStore>(), left));

            foreach (var id in ids)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                if (await TryAsync(id, change, cancellationToken))
                {
                    changed++;
                }
                else
                {
                    left++;
                }
            }

            if (ids.Count < BatchSize)
            {
                break;
            }
        }

        return changed;
    }

    private async Task<bool> TryAsync(string id, Func<DefaultPaymentAuthorizationService, string, Task<bool>> change, CancellationToken cancellationToken)
    {
        var changed = false;

        try
        {
            await InScopeAsync(async services => changed = await change(services.GetRequiredService<DefaultPaymentAuthorizationService>(), id));
        }
        catch (Exception exception) when (!exception.IsFatal() && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(exception, "The upkeep of the payment authorization '{AuthorizationId}' failed; it is tried again next time.", id.SanitizeLogValue());
        }

        return changed;
    }

    private async Task InScopeAsync(Func<IServiceProvider, Task> operation)
    {
        if (ShellScope.Current is not null)
        {
            await ShellScope.UsingChildScopeAsync(scope => operation(scope.ServiceProvider));

            return;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        await operation(scope.ServiceProvider);
    }
}
