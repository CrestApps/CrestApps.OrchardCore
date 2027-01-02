using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// Counts a campaign's dialer calls that a person answered and the ones that were abandoned.
/// </summary>
public interface IDialerCampaignAnswerReader
{
    /// <summary>
    /// Returns the days that had an answered call, oldest first.
    /// </summary>
    /// <param name="campaignId">The campaign.</param>
    /// <param name="from">The first day to count, in coordinated universal time.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<IReadOnlyCollection<AbandonmentDay>> GetDaysAsync(string campaignId, DateOnly from, CancellationToken cancellationToken = default);
}
