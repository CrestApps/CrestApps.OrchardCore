using System.Collections.Concurrent;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// A phone provider without a phone: a test says how each call stands, and hold and hang up change it. It doesn't know a
/// call the test never set, as a provider doesn't know a call that is long over.
/// </summary>
public sealed class TestPhoneProvider : ITelephonyProvider, ITelephonyCallControlProvider, ITelephonyHoldProvider, ITelephonyCallStateProvider
{
    /// <summary>
    /// The technical name of the provider.
    /// </summary>
    public const string ProviderName = "TestPhone";

    private static readonly ConcurrentDictionary<string, CallState> _calls = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public LocalizedString Name => new(ProviderName, "Test phone");

    /// <inheritdoc/>
    public TelephonyCapabilities Capabilities
        => TelephonyCapabilities.Dial | TelephonyCapabilities.Hangup | TelephonyCapabilities.Hold | TelephonyCapabilities.Resume;

    /// <summary>
    /// Gets how a call stands.
    /// </summary>
    /// <param name="callId">The call identifier.</param>
    public static CallState? GetState(string callId)
        => _calls.TryGetValue(callId, out var state) ? state : null;

    /// <summary>
    /// Sets how a call stands.
    /// </summary>
    /// <param name="callId">The call identifier.</param>
    /// <param name="state">The state.</param>
    public static void SetState(string callId, CallState state)
        => _calls[callId] = state;

    /// <inheritdoc/>
    public Task<TelephonyResult> DialAsync(DialRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult(Change(Guid.NewGuid().ToString("N"), CallState.Connected));

    /// <inheritdoc/>
    public Task<TelephonyResult> HangupAsync(CallReference call, CancellationToken cancellationToken = default)
        => Task.FromResult(Change(call.CallId, CallState.Disconnected));

    /// <inheritdoc/>
    public Task<TelephonyResult> HoldAsync(CallReference call, CancellationToken cancellationToken = default)
        => Task.FromResult(Change(call.CallId, CallState.OnHold));

    /// <inheritdoc/>
    public Task<TelephonyResult> ResumeAsync(CallReference call, CancellationToken cancellationToken = default)
        => Task.FromResult(Change(call.CallId, CallState.Connected));

    /// <inheritdoc/>
    public Task<TelephonyCallLookupResult> GetCallStateAsync(string callId, CancellationToken cancellationToken = default)
        => Task.FromResult(new TelephonyCallLookupResult
        {
            Succeeded = true,
            Found = _calls.ContainsKey(callId),
            Call = _calls.TryGetValue(callId, out var state) ? CreateCall(callId, state) : null,
        });

    private static TelephonyResult Change(string callId, CallState state)
    {
        SetState(callId, state);

        return TelephonyResult.Success(CreateCall(callId, state));
    }

    private static TelephonyCall CreateCall(string callId, CallState state)
        => new()
        {
            CallId = callId,
            State = state,
            IsOnHold = state == CallState.OnHold,
            ProviderName = ProviderName,
        };
}
