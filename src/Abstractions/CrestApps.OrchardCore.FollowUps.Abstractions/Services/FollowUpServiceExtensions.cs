using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// Shorter calls of <see cref="IFollowUpService"/>.
/// </summary>
public static class FollowUpServiceExtensions
{
    /// <summary>
    /// Schedules a follow-up of a record by a kind, on the kind's schedule.
    /// </summary>
    /// <param name="service">The follow-up service.</param>
    /// <param name="kind">The kind's name.</param>
    /// <param name="subject">The record.</param>
    /// <param name="anchorUtc">The time the steps are counted from, in UTC.</param>
    /// <param name="recipient">Who the follow-up is for; optional.</param>
    /// <param name="data">Values the kind's handler and workflows read; optional.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The follow-up, or <see langword="null"/> when the kind is turned off or has no step.</returns>
    public static Task<FollowUp> ScheduleAsync(
        this IFollowUpService service,
        string kind,
        RecordRef subject,
        DateTime anchorUtc,
        PartyRef recipient = default,
        IDictionary<string, string> data = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(service);

        return service.ScheduleAsync(new FollowUpRequest
        {
            Kind = kind,
            Subject = subject,
            AnchorUtc = anchorUtc,
            Recipient = recipient,
            Data = data,
        }, cancellationToken);
    }
}
