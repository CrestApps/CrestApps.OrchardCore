using CrestApps.OrchardCore.Omnichannel.Voice.Models;

namespace CrestApps.OrchardCore.Omnichannel.Voice.Services;

/// <summary>
/// The keys a caller presses on an AI voice call: offered first to a private secure entry the call may have open, and
/// otherwise gathered into one turn on a turn-based call.
/// </summary>
public sealed class CallerKeypad
{
    private readonly ITurnBasedCallerKeys _callerKeys;
    private readonly ISecureKeypadCaptureStore _secureCaptures;

    /// <summary>
    /// Initializes a new instance of the <see cref="CallerKeypad"/> class.
    /// </summary>
    /// <param name="callerKeys">Gathers the keys of a turn-based call into one turn.</param>
    /// <param name="secureCaptures">Holds the private keypad entry a call may have open, on every node.</param>
    public CallerKeypad(ITurnBasedCallerKeys callerKeys, ISecureKeypadCaptureStore secureCaptures)
    {
        _callerKeys = callerKeys;
        _secureCaptures = secureCaptures;
    }

    /// <summary>
    /// Offers keys the caller pressed to the secure entry open on their call.
    /// </summary>
    /// <param name="activityId">The call's activity.</param>
    /// <param name="digits">The keys.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What became of the keys.</returns>
    public Task<SecureKeypadEntry> OfferSecureAsync(string activityId, string digits, CancellationToken cancellationToken = default)
        => _secureCaptures.OfferAsync(activityId, digits, cancellationToken);

    /// <summary>
    /// Adds the keys of one provider event to the caller's turn on a turn-based call.
    /// </summary>
    /// <param name="voiceEvent">The <see cref="VoiceAgentEventKind.DigitsReceived"/> event.</param>
    public void Collect(VoiceAgentEvent voiceEvent)
        => _callerKeys.Collect(voiceEvent);

    /// <summary>
    /// Drops keys collected on a call that has ended.
    /// </summary>
    /// <param name="activityId">The call's activity.</param>
    public void ForgetCollected(string activityId)
        => _callerKeys.Forget(activityId);

    /// <summary>
    /// Ends the secure entry a call that has ended never finished.
    /// </summary>
    /// <param name="activityId">The call's activity.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public Task ForgetSecureAsync(string activityId, CancellationToken cancellationToken = default)
        => _secureCaptures.ForgetAsync(activityId, cancellationToken);
}
