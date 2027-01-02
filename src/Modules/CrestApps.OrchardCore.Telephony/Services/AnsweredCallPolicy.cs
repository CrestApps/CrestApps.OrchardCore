using CrestApps.OrchardCore.Telephony.Models;

namespace CrestApps.OrchardCore.Telephony.Services;

/// <summary>
/// When the user of a call the provider tracks was last on it. The provider's word that the call ended can be missing or
/// late, so the reconciliation sweep notes each time the provider confirms the call.
/// </summary>
internal static class AnsweredCallPolicy
{
    // The sweep looks every minute, so a call that is gone within this time of its last confirmation ended just now.
    private static readonly TimeSpan _confirmationWindow = TimeSpan.FromMinutes(2);

    // Several pages may ask at once; one confirmation is enough for them all.
    private static readonly TimeSpan _confirmationInterval = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Records that the provider still has the call the user is on. Returns whether anything changed.
    /// </summary>
    public static bool MarkLive(TelephonyInteraction interaction, DateTime utcNow)
    {
        if (interaction.AnsweredUtc is null ||
            interaction.AwaitingAnswer ||
            interaction.Outcome != CallOutcome.InProgress ||
            utcNow - interaction.LastLiveUtc < _confirmationInterval)
        {
            return false;
        }

        interaction.LastLiveUtc = utcNow;

        return true;
    }

    /// <summary>
    /// When a call that is over, but whose end nobody reported, ended: now when it was up a moment ago, otherwise when it
    /// was last known to be up. <see langword="null"/> when the user was never on it.
    /// </summary>
    public static DateTime? FindEndUtc(TelephonyInteraction interaction, DateTime utcNow)
    {
        if (interaction.AnsweredUtc is not { } lastKnownUtc)
        {
            return null;
        }

        if (interaction.LastLiveUtc > lastKnownUtc)
        {
            lastKnownUtc = interaction.LastLiveUtc.Value;
        }

        return utcNow - lastKnownUtc <= _confirmationWindow ? utcNow : lastKnownUtc;
    }

    /// <summary>
    /// Settles an answered call the provider no longer has. Returns whether the call was still in progress.
    /// </summary>
    public static bool SettleUnreported(TelephonyInteraction interaction, DateTime utcNow)
    {
        if (interaction.Outcome != CallOutcome.InProgress || FindEndUtc(interaction, utcNow) is not { } endedUtc)
        {
            return false;
        }

        interaction.Outcome = CallOutcome.Completed;
        interaction.AwaitingAnswer = false;
        interaction.EndedUtc = endedUtc;
        interaction.DurationSeconds = Math.Max(0, (endedUtc - interaction.StartedUtc).TotalSeconds);

        return true;
    }
}
