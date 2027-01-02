using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// What a carrier adapter does with a leg: uses its permit right before the contact, reports what came of it, and asks
/// again for a leg that is made later than the permit lasts.
/// </summary>
public sealed class OutboundLegs
{
    private readonly Lazy<IOutboundRulesGate> _gate;
    private readonly IOutboundLegGuard _guard;
    private readonly IOutboundAttemptReporter _reporter;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundLegs"/> class.
    /// </summary>
    /// <param name="gate">Confirms the attempts.</param>
    /// <param name="guard">Uses the permits.</param>
    /// <param name="reporter">Keeps what came of each attempt.</param>
    /// <param name="logger">The logger.</param>
    public OutboundLegs(
        Lazy<IOutboundRulesGate> gate,
        IOutboundLegGuard guard,
        IOutboundAttemptReporter reporter,
        ILogger<OutboundLegs> logger)
    {
        _gate = gate;
        _guard = guard;
        _reporter = reporter;
        _logger = logger;
    }

    /// <summary>
    /// Uses the leg's permit. Call it right before the carrier is asked, and don't ask the carrier when it gives a problem.
    /// </summary>
    /// <param name="leg">The leg.</param>
    /// <param name="channel">The channel, a <see cref="Consent.ConsentChannels"/> value.</param>
    /// <param name="callerId">The number the carrier is told to show, or nothing for its own default.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The problem, or <see langword="null"/> when the contact can be made.</returns>
    public async Task<OutboundPermitProblem?> TryUseAsync(
        OutboundLeg leg,
        string channel,
        string callerId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(leg);

        try
        {
            await _guard.UseAsync(leg, channel, ToNumber(callerId), cancellationToken);

            return null;
        }
        catch (OutboundPermitException exception)
        {
            _logger.LogError(exception, "An outbound contact isn't made, because its permit can't be used: {Problem}.", exception.Problem);

            return exception.Problem;
        }
    }

    /// <summary>
    /// Keeps what came of a contact. An internal leg has nothing to keep.
    /// </summary>
    /// <param name="leg">The leg.</param>
    /// <param name="state">What the carrier said.</param>
    /// <param name="providerReference">The carrier's id of the call or the message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public Task ReportAsync(
        OutboundLeg leg,
        OutboundAttemptState state,
        string providerReference = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(leg);

        return leg.IsInternal
            ? Task.CompletedTask
            : _reporter.ReportAsync(leg.Permit, state, providerReference, cancellationToken);
    }

    /// <summary>
    /// Asks again for an attempt that was decided before, such as the number an agent's phone is connected to once it
    /// answers.
    /// </summary>
    /// <param name="attemptKey">The attempt.</param>
    /// <param name="callerId">The number the carrier is told to show, or nothing for its own default.</param>
    /// <param name="role">What the leg is for, an <see cref="OutboundLegRoles"/> value.</param>
    /// <param name="isRepeat">Whether the same leg is rung again within the attempt.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The decision, with the permit when the contact may still be made.</returns>
    public async Task<OutboundConfirmation> ConfirmAsync(
        string attemptKey,
        string callerId,
        string role = OutboundLegRoles.Destination,
        bool isRepeat = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(role);

        // Without a key there is no such attempt, which the gate refuses like any other it doesn't know.
        var confirmation = await _gate.Value.ConfirmAsync(string.IsNullOrEmpty(attemptKey) ? "none" : attemptKey, new OutboundConfirmOptions
        {
            CallerId = ToNumber(callerId),
            LegRole = role,
            IsRepeat = isRepeat,
        }, cancellationToken);

        if (!confirmation.IsAllowed)
        {
            _logger.LogWarning("An outbound attempt that was decided before isn't made now: {Reason}.", confirmation.Decision.ReasonCode);
        }

        return confirmation;
    }

    private static PhoneNumber ToNumber(string callerId)
        => PhoneNumber.TryFromE164(callerId?.Trim(), out var number) ? number : default;
}
