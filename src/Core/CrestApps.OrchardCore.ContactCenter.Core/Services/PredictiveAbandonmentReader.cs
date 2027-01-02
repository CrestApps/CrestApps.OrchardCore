using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// Reads the abandonment shares over-dialing steers by: how the profile does right now, and how the profile and the
/// campaign do over the time the law looks at. The law counts a campaign, and several can share one profile, so the
/// worse of the two steers.
/// </summary>
public sealed class PredictiveAbandonmentReader
{
    private readonly IEnumerable<IDialerAbandonmentStatisticsProvider> _providers;
    private readonly IDialerCampaignAnswerReader _campaigns;
    private readonly IClock _clock;
    private readonly ContactCenterPredictiveDialingOptions _options;
    private readonly ContactCenterComplianceOptions _complianceOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="PredictiveAbandonmentReader"/> class.
    /// </summary>
    /// <param name="providers">The abandonment statistics a profile's cap is enforced on.</param>
    /// <param name="campaigns">Counts the answered and abandoned calls of a campaign.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="options">The predictive dialing options, for the long window.</param>
    /// <param name="complianceOptions">The compliance options, for the rolling window.</param>
    public PredictiveAbandonmentReader(
        IEnumerable<IDialerAbandonmentStatisticsProvider> providers,
        IDialerCampaignAnswerReader campaigns,
        IClock clock,
        IOptions<ContactCenterPredictiveDialingOptions> options,
        IOptions<ContactCenterComplianceOptions> complianceOptions)
    {
        _providers = providers;
        _campaigns = campaigns;
        _clock = clock;
        _options = options.Value;
        _complianceOptions = complianceOptions.Value;
    }

    /// <summary>
    /// Fills in the abandonment shares of a pacing cycle.
    /// </summary>
    /// <param name="input">What the cycle is decided from.</param>
    /// <param name="profileId">The dialer profile.</param>
    /// <param name="queueId">The queue the cycle dials for.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task ReadAsync(PredictivePacingInput input, string profileId, string queueId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var rolling = await GetStatisticsAsync(profileId, TimeSpan.FromMinutes(Math.Max(1, _complianceOptions.AbandonmentRollingWindowMinutes)), cancellationToken);
        input.AbandonmentRatePercent = GetPercent(rolling);
        input.AbandonmentSampleSize = rolling?.LiveAnswers ?? 0;

        var days = Math.Max(1, _options.ComplianceWindowDays);
        var profile = GetPercent(await GetStatisticsAsync(profileId, TimeSpan.FromDays(days), cancellationToken));

        // Without the profile's own count nothing is measured, and a dialer that can't measure doesn't over-dial.
        input.ComplianceAbandonmentRatePercent = profile is double measured
            ? Math.Max(measured, await GetCampaignPercentAsync(queueId, days, cancellationToken))
            : null;
    }

    private async Task<double> GetCampaignPercentAsync(string queueId, int days, CancellationToken cancellationToken)
    {
        var campaignId = ContactCenterConstants.CampaignQueue.GetCampaignId(queueId);

        if (string.IsNullOrEmpty(campaignId))
        {
            return 0;
        }

        var today = DateOnly.FromDateTime(_clock.UtcNow);
        var counted = await _campaigns.GetDaysAsync(campaignId, today.AddDays(1 - days), cancellationToken);

        return AbandonmentRule.GetPercent(counted, new AbandonmentParameters { WindowDays = days }, today);
    }

    private async Task<DialerAbandonmentStatistics> GetStatisticsAsync(string profileId, TimeSpan window, CancellationToken cancellationToken)
    {
        foreach (var provider in _providers)
        {
            var statistics = await provider.GetStatisticsAsync(profileId, window, cancellationToken);

            if (statistics is not null)
            {
                return statistics;
            }
        }

        return null;
    }

    private static double? GetPercent(DialerAbandonmentStatistics statistics)
        => statistics is null || statistics.LiveAnswers <= 0
            ? null
            : (double)statistics.AbandonedCalls / statistics.LiveAnswers * 100;
}
