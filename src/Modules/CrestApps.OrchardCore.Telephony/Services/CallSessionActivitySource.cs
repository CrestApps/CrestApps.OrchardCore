using CrestApps.Core.Support;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Telephony.Services;

/// <summary>
/// A person on a call is active, although they may not touch the page for as long as it lasts. A call that rings, that
/// they never answered or that is over doesn't count, and neither does a record of a call that nobody closed.
/// </summary>
/// <remarks>
/// The provider is asked about each call on record, so a record that never got its end holds nothing open: such a call
/// counts until it was last known to be up. When the provider can't say, the record is believed only for a call the person
/// was on, and only up to <see cref="TelephonyCoordinationOptions.ClientRecordedCallMaxAge"/> after it started: an outage
/// of the provider must not sign out everybody on a call. A call the soft phone placed itself counts for as long as the
/// phone reports it, and then until its last report.
/// </remarks>
internal sealed class CallSessionActivitySource : ISessionActivitySource
{
    // Enough to find the last call that ended among the ones that were missed after it.
    private const int RecentCalls = 25;

    private static readonly TimeSpan _lookupTimeout = TimeSpan.FromSeconds(5);

    private readonly ITelephonyInteractionStore _interactionStore;
    private readonly ITelephonyProviderResolver _providerResolver;
    private readonly IClock _clock;
    private readonly TelephonyCoordinationOptions _options;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CallSessionActivitySource"/> class.
    /// </summary>
    /// <param name="interactionStore">The telephony interaction store.</param>
    /// <param name="providerResolver">The telephony provider resolver.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="options">How long a call without a provider's word is believed.</param>
    /// <param name="logger">The logger.</param>
    public CallSessionActivitySource(
        ITelephonyInteractionStore interactionStore,
        ITelephonyProviderResolver providerResolver,
        IClock clock,
        IOptions<TelephonyCoordinationOptions> options,
        ILogger<CallSessionActivitySource> logger)
    {
        _interactionStore = interactionStore;
        _providerResolver = providerResolver;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<DateTime?> GetLastActiveUtcAsync(string userId, DateTime sinceUtc, CancellationToken cancellationToken = default)
    {
        var utcNow = _clock.UtcNow;
        DateTime? lastUtc = null;

        foreach (var call in await _interactionStore.GetActiveByUserAsync(userId, cancellationToken))
        {
            var onCallUtc = await FindLastOnCallAsync(call, utcNow, cancellationToken);

            if (onCallUtc == utcNow)
            {
                return utcNow;
            }

            lastUtc = Latest(lastUtc, onCallUtc);
        }

        // The idle time starts when the last call they were on ended.
        foreach (var call in await _interactionStore.GetRecentAsync(userId, RecentCalls, cancellationToken))
        {
            lastUtc = Latest(lastUtc, FindEnd(call));
        }

        return lastUtc > sinceUtc ? lastUtc : null;
    }

    // When the person was last on a call whose record is still open: now while it goes on.
    private async Task<DateTime?> FindLastOnCallAsync(TelephonyInteraction call, DateTime utcNow, CancellationToken cancellationToken)
    {
        if (call.AwaitingAnswer || string.IsNullOrWhiteSpace(call.CallId))
        {
            return null;
        }

        if (ClientRecordedCallPolicy.IsClientRecorded(call))
        {
            if (!ClientRecordedCallPolicy.IsConnected(call))
            {
                return null;
            }

            // The phone can't report while the site is unreachable, and only a session that goes on lets it report again.
            return ClientRecordedCallPolicy.HasGoneSilent(call, utcNow, _options.ClientRecordedCallSilenceTimeout)
                ? ClientRecordedCallPolicy.LastHeardUtc(call)
                : utcNow;
        }

        // A provider that only says the call is alive says so while the far end still rings, too.
        if (call.AnsweredUtc is null && call.Direction == CallDirection.Outbound)
        {
            return null;
        }

        var (isKnown, isUp) = await LookUpAsync(call, cancellationToken);

        if (isKnown ? isUp : call.AnsweredUtc.HasValue && utcNow - call.StartedUtc <= _options.ClientRecordedCallMaxAge)
        {
            return utcNow;
        }

        return AnsweredCallPolicy.FindEndUtc(call, utcNow);
    }

    // Whether the call goes on, as far as its provider can say.
    private async Task<(bool IsKnown, bool IsUp)> LookUpAsync(TelephonyInteraction call, CancellationToken cancellationToken)
    {
        try
        {
            // The default provider owns a call that was placed through it under another name.
            var provider = await _providerResolver.GetAsync(call.ProviderName) ?? await _providerResolver.GetAsync();

            if (provider is null)
            {
                return (true, false);
            }

            if (provider is not ITelephonyCallStateProvider stateProvider)
            {
                return (false, false);
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_lookupTimeout);

            var lookup = await stateProvider.GetCallStateAsync(call.CallId, timeout.Token);

            return lookup.Succeeded && (!lookup.Found || lookup.Call is not null)
                ? (true, lookup.Found && lookup.Call.State is CallState.Connected or CallState.OnHold)
                : (false, false);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception, "The provider could not be asked whether the call '{CallId}' goes on.", call.CallId.SanitizeLogValue());

            return (false, false);
        }
    }

    // When a settled call the person was on ended, however it ended.
    private static DateTime? FindEnd(TelephonyInteraction call)
    {
        if (call.Outcome == CallOutcome.InProgress || call.EndedUtc is not { } endedUtc)
        {
            return null;
        }

        if (ClientRecordedCallPolicy.IsClientRecorded(call))
        {
            return call.Outcome == CallOutcome.Completed ? endedUtc : null;
        }

        return call.AnsweredUtc is null ? null
            : call.EndIsUnknown ? AnsweredCallPolicy.FindEndUtc(call, endedUtc)
            : endedUtc;
    }

    private static DateTime? Latest(DateTime? first, DateTime? second)
        => first is null || second > first ? second : first;
}
