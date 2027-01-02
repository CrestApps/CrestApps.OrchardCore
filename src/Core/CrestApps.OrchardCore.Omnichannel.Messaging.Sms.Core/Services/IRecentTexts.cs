namespace CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services;

/// <summary>
/// Knows who texted the site lately, which makes a text to them an answer.
/// </summary>
public interface IRecentTexts
{
    /// <summary>
    /// Returns whether a number texted the site since a time.
    /// </summary>
    /// <param name="address">The number.</param>
    /// <param name="sinceUtc">The time.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<bool> HasWrittenAsync(string address, DateTime sinceUtc, CancellationToken cancellationToken = default);
}
