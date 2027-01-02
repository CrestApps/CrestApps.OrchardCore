using CrestApps.OrchardCore.Telephony.Models;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Telephony.Services;

/// <summary>
/// The decisions about a call an earlier version's soft phone placed itself: a <see cref="TelephonyInteraction"/> with a
/// call id but no provider identity, which the platform never saw and cannot look up. The server places every call now, so
/// what is left is settling those that were up when the site was updated, from the last report heard of each
/// (<see cref="ClientRecordedCallActivity"/>).
/// </summary>
internal static class ClientRecordedCallPolicy
{
    /// <summary>
    /// Whether the interaction is one the client recorded itself.
    /// </summary>
    public static bool IsClientRecorded(TelephonyInteraction interaction)
        => interaction is not null &&
            !string.IsNullOrWhiteSpace(interaction.CallId) &&
            string.IsNullOrWhiteSpace(interaction.ProviderName);

    /// <summary>
    /// When the phone was last heard from about the call: its last report, else when the call started.
    /// </summary>
    public static DateTime LastHeardUtc(TelephonyInteraction interaction)
    {
        var lastReportedUtc = ActivityOf(interaction)?.LastReportedUtc;

        return lastReportedUtc.HasValue && lastReportedUtc.Value > interaction.StartedUtc
            ? lastReportedUtc.Value
            : interaction.StartedUtc;
    }

    /// <summary>
    /// Whether the phone has not reported the call, still in progress, for longer than <paramref name="silenceTimeout"/>.
    /// </summary>
    public static bool HasGoneSilent(TelephonyInteraction interaction, DateTime utcNow, TimeSpan silenceTimeout)
        => IsClientRecorded(interaction) &&
            interaction.Outcome == CallOutcome.InProgress &&
            interaction.StartedUtc != default &&
            utcNow - LastHeardUtc(interaction) > silenceTimeout;

    /// <summary>
    /// Settles a call the phone stopped reporting, as of the last moment it was heard from. Returns whether the call was
    /// still in progress.
    /// </summary>
    public static bool SettleUnreported(TelephonyInteraction interaction)
    {
        if (interaction is null || interaction.Outcome != CallOutcome.InProgress)
        {
            return false;
        }

        var activity = ActivityOf(interaction) ?? new ClientRecordedCallActivity();

        Settle(interaction, activity.ConnectedUtc is not null, LastHeardUtc(interaction));

        activity.EndedUnreported = true;
        interaction.Put(activity);

        return true;
    }

    private static void Settle(TelephonyInteraction interaction, bool connected, DateTime endedUtc)
    {
        interaction.Outcome = connected ? CallOutcome.Completed : CallOutcome.Canceled;
        interaction.EndedUtc = endedUtc;
        interaction.DurationSeconds = Math.Max(0, (endedUtc - interaction.StartedUtc).TotalSeconds);
    }

    private static ClientRecordedCallActivity ActivityOf(TelephonyInteraction interaction)
        => interaction is not null && interaction.TryGet<ClientRecordedCallActivity>(out var activity) ? activity : null;
}
