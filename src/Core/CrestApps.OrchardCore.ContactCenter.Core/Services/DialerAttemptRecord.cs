using System.Globalization;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// Records how an attempt the dialer placed ended. A workflow can act on it, and the dialer dispositions an attempt that
/// never reached an agent from it (see <c>DialerAttemptOutcomeHandler</c>), so whatever ends such a call has to record it.
/// </summary>
internal static class DialerAttemptRecord
{
    /// <summary>
    /// Records the end of an attempt. An attempt is recorded once, however many ends are reported for its call.
    /// </summary>
    /// <param name="auditRecorder">The recorder.</param>
    /// <param name="attempt">What is known about the call, without the attempt's own details.</param>
    /// <param name="session">The call, or <see langword="null"/> when none is on record.</param>
    /// <param name="interaction">The interaction of the call.</param>
    /// <param name="occurredUtc">When the call ended.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static Task RecordCompletedAsync(
        IContactCenterAuditRecorder auditRecorder,
        CallLifecycleEventData attempt,
        CallSession session,
        Interaction interaction,
        DateTime occurredUtc,
        CancellationToken cancellationToken)
    {
        attempt.Outcome = DialerCallMetadata.GetOutcome(interaction) ?? DialerAttemptOutcomes.Resolve(
            session?.HangupCause,
            session?.AnsweredUtc.HasValue == true || interaction.AnsweredUtc.HasValue);
        attempt.PhoneNumber = string.IsNullOrWhiteSpace(interaction.CustomerAddress)
            ? session?.ToAddress
            : interaction.CustomerAddress;
        AddDetails(attempt, interaction);

        return auditRecorder.RecordCallAsync(
            ContactCenterConstants.Events.DialerAttemptCompleted,
            attempt,
            occurredUtc,
            ContactCenterActor.Provider(session?.ProviderName ?? interaction.ProviderName),
            $"dial:{ContactCenterConstants.Events.DialerAttemptCompleted}:{interaction.ItemId}:{session?.ProviderCallId ?? interaction.ProviderInteractionId}",
            cancellationToken);
    }

    private static void AddDetails(CallLifecycleEventData data, Interaction interaction)
    {
        var profileId = DialerCallMetadata.GetDialerProfileId(interaction);

        if (!string.IsNullOrEmpty(profileId))
        {
            data.Details["dialerProfileId"] = profileId;
        }

        if (DialerCallMetadata.GetAttemptNumber(interaction) is { } attemptNumber)
        {
            data.Details["attemptNumber"] = attemptNumber.ToString(CultureInfo.InvariantCulture);
        }

        if (DialerCallMetadata.GetMaxAttempts(interaction) is { } maxAttempts)
        {
            data.Details["maxAttempts"] = maxAttempts.ToString(CultureInfo.InvariantCulture);
        }

        data.Details["agentJoined"] = DialerCallMetadata.HasAgentJoined(interaction) ? bool.TrueString : bool.FalseString;
    }
}
