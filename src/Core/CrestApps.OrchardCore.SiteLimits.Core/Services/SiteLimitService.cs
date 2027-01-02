using CrestApps.OrchardCore.SiteLimits.Core.Telemetry;
using CrestApps.OrchardCore.SiteLimits.Models;
using CrestApps.OrchardCore.SiteLimits.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.SiteLimits.Core.Services;

/// <summary>
/// Answers from the plan of the site, what its meters count and what was granted and is not saved yet.
/// </summary>
public sealed class SiteLimitService : ISiteLimitService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(30);

    private readonly SitePlanLimits _limits;
    private readonly SiteLimitHolds _holds;
    private readonly IEnumerable<ISiteUsageMeter> _meters;
    private readonly IDistributedLock _distributedLock;
    private readonly ILogger _logger;

    // What this scope was granted. The meters see its own work before it is saved, so it isn't counted twice.
    private readonly HashSet<string> _ownHolds = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteLimitService"/> class.
    /// </summary>
    /// <param name="limits">The limits of the plan.</param>
    /// <param name="holds">What was granted and is not saved yet.</param>
    /// <param name="meters">What the site counts.</param>
    /// <param name="distributedLock">The lock that lets one check of a kind decide at a time.</param>
    /// <param name="logger">The logger.</param>
    public SiteLimitService(
        SitePlanLimits limits,
        SiteLimitHolds holds,
        IEnumerable<ISiteUsageMeter> meters,
        IDistributedLock distributedLock,
        ILogger<SiteLimitService> logger)
    {
        _limits = limits;
        _holds = holds;
        _meters = meters;
        _distributedLock = distributedLock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<SiteLimitCheck> CheckAsync(string kind, long amount = 1, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);
        ArgumentOutOfRangeException.ThrowIfNegative(amount);

        var (limit, exception) = await _limits.GetLimitAsync(kind);

        // A site without a limit pays nothing for the question.
        if (limit is null || FindMeter(kind) is not { } meter)
        {
            return new SiteLimitCheck(true, new SiteUsage(kind, limit, null) { Exception = exception });
        }

        if (amount == 0)
        {
            var now = new SiteUsage(kind, limit, await MeasureAsync(meter, cancellationToken)) { Exception = exception };

            return Answer(kind, now.Used is null || now.Left > 0, now);
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(GetLockKey(kind), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            SiteLimitsTelemetry.RecordCheck(kind, SiteLimitsTelemetry.OutcomeBusy);

            return new SiteLimitCheck(false, new SiteUsage(kind, limit, null) { Exception = exception }) { IsBusy = true };
        }

        await using var acquiredLock = locker;

        // A meter that fails must not stop the site from working.
        if (await MeasureAsync(meter, cancellationToken) is not { } measured)
        {
            return new SiteLimitCheck(true, new SiteUsage(kind, limit, null) { Exception = exception });
        }

        var usage = new SiteUsage(kind, limit, measured + await _holds.CountAsync(kind, _ownHolds, cancellationToken)) { Exception = exception };
        var isAllowed = amount <= usage.Left;

        if (isAllowed)
        {
            var id = await _holds.AddAsync(kind, amount, cancellationToken);

            _ownHolds.Add(id);
            LetGoOnceSaved(kind, id);
        }

        return Answer(kind, isAllowed, usage);
    }

    /// <inheritdoc/>
    public async Task<SiteUsage> GetAsync(string kind, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);

        var (limit, exception) = await _limits.GetLimitAsync(kind);
        var meter = FindMeter(kind);

        return new SiteUsage(meter?.Kind ?? kind, limit, meter is null ? null : await MeasureAsync(meter, cancellationToken)) { Exception = exception };
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<SiteUsage>> MeasureAllAsync(CancellationToken cancellationToken = default)
    {
        var usages = new List<SiteUsage>();

        foreach (var kind in _meters.Select(meter => meter.Kind).Concat(_limits.GetKinds()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray())
        {
            usages.Add(await GetAsync(kind, cancellationToken));
        }

        return usages;
    }

    private static SiteLimitCheck Answer(string kind, bool isAllowed, SiteUsage usage)
    {
        SiteLimitsTelemetry.RecordCheck(kind, isAllowed ? SiteLimitsTelemetry.OutcomeAllowed : SiteLimitsTelemetry.OutcomeRefused);

        return new SiteLimitCheck(isAllowed, usage);
    }

    private ISiteUsageMeter FindMeter(string kind)
        => _meters.FirstOrDefault(meter => string.Equals(meter.Kind, kind, StringComparison.OrdinalIgnoreCase));

    private async Task<long?> MeasureAsync(ISiteUsageMeter meter, CancellationToken cancellationToken)
    {
        try
        {
            return Math.Max(0, await meter.MeasureAsync(cancellationToken));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "The meter '{Meter}' could not count '{Kind}', so its limit was not applied.", meter.GetType().Name, meter.Kind);
            SiteLimitsTelemetry.RecordCheck(meter.Kind, SiteLimitsTelemetry.OutcomeUnmeasured);

            return null;
        }
    }

    // Deferred tasks run after the scope saved its work, when the meter can see what the hold was for.
    private static void LetGoOnceSaved(string kind, string id)
    {
        if (ShellScope.Current is null)
        {
            return;
        }

        ShellScope.AddDeferredTask(async scope =>
        {
            var (locker, locked) = await scope.ServiceProvider.GetRequiredService<IDistributedLock>().TryAcquireLockAsync(GetLockKey(kind), _lockTimeout, _lockExpiration);

            if (locked)
            {
                await using var acquiredLock = locker;
                await scope.ServiceProvider.GetRequiredService<SiteLimitHolds>().RemoveAsync(kind, id);
            }
        });
    }

    private static string GetLockKey(string kind)
        => "SITE_LIMIT_" + kind.ToUpperInvariant();
}
