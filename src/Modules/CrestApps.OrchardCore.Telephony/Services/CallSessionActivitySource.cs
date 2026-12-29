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
/// The provider is asked about each call on record, so a record that never got its end holds nothing open. When the
/// provider can't say, the record is believed only for a call the person was on, and only up to
/// <see cref="TelephonyCoordinationOptions.ClientRecordedCallMaxAge"/>: an outage of the provider must not sign out
/// everybody on a call. A call the soft phone placed itself counts while the phone goes on reporting it.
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
        foreach (var call in await _interactionStore.GetActiveByUserAsync(userId, cancellationToken))
        {
            if (await IsOnCallAsync(call, cancellationToken))
            {
                return _clock.UtcNow;
            }
        }

        // The idle time starts when the last call they were on ended.
        var recent = await _interactionStore.GetRecentAsync(userId, RecentCalls, cancellationToken);
        var endedUtc = recent.Where(WasOnCall).Max(call => call.EndedUtc);

        return endedUtc > sinceUtc ? endedUtc : null;
    }

    private async Task<bool> IsOnCallAsync(TelephonyInteraction call, CancellationToken cancellationToken)
    {
        if (call.AwaitingAnswer || string.IsNullOrWhiteSpace(call.CallId))
        {
            return false;
        }

        if (ClientRecordedCallPolicy.IsClientRecorded(call))
        {
            return ClientRecordedCallPolicy.IsConnected(call) &&
                !ClientRecordedCallPolicy.HasGoneSilent(call, _clock.UtcNow, _options.ClientRecordedCallSilenceTimeout) &&
                IsRecent(call);
        }

        // The default provider owns a call that was placed through it under another name.
        var provider = await _providerResolver.GetAsync(call.ProviderName) ?? await _providerResolver.GetAsync();

        if (provider is null)
        {
            return false;
        }

        var lookup = provider is ITelephonyCallStateProvider stateProvider
            ? await LookUpAsync(stateProvider, call, cancellationToken)
            : null;

        if (lookup is not { Succeeded: true } || (lookup.Found && lookup.Call is null))
        {
            return call.AnsweredUtc.HasValue && IsRecent(call);
        }

        return lookup.Found && lookup.Call.State is CallState.Connected or CallState.OnHold;
    }

    private async Task<TelephonyCallLookupResult> LookUpAsync(ITelephonyCallStateProvider provider, TelephonyInteraction call, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_lookupTimeout);

            return await provider.GetCallStateAsync(call.CallId, timeout.Token);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception, "The provider could not be asked whether the call '{CallId}' goes on.", call.CallId.SanitizeLogValue());

            return null;
        }
    }

    private bool IsRecent(TelephonyInteraction call)
        => _clock.UtcNow - call.StartedUtc <= _options.ClientRecordedCallMaxAge;

    private static bool WasOnCall(TelephonyInteraction call)
        => call.Outcome == CallOutcome.Completed &&
            (call.AnsweredUtc.HasValue || ClientRecordedCallPolicy.IsClientRecorded(call));
}
