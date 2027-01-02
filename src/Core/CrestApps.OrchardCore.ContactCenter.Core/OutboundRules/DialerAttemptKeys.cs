using System.Globalization;

namespace CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;

/// <summary>
/// Gives the key the outbound rules know one call of a record by.
/// </summary>
public static class DialerAttemptKeys
{
    /// <summary>
    /// Returns the key.
    /// </summary>
    /// <param name="activityItemId">The record.</param>
    /// <param name="dialNumber">Which call of the record it is, counted from 1.</param>
    public static string Get(string activityItemId, int dialNumber)
        => $"dial:{activityItemId}:{Math.Max(1, dialNumber).ToString(CultureInfo.InvariantCulture)}";
}
