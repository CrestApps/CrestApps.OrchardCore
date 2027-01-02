using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter.Integration;

/// <summary>
/// The answered and abandoned calls of the harness's campaigns.
/// </summary>
internal sealed class HarnessCampaignAnswers : IDialerCampaignAnswerReader
{
    private readonly Dictionary<string, (int Answered, int Abandoned)> _campaigns = new(StringComparer.Ordinal);

    public void Seed(string campaignId, int answered, int abandoned)
        => _campaigns[campaignId] = (answered, abandoned);

    public Task<IReadOnlyCollection<AbandonmentDay>> GetDaysAsync(string campaignId, DateOnly from, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyCollection<AbandonmentDay>>(_campaigns.TryGetValue(campaignId, out var counted)
            ? [new AbandonmentDay { Day = from, Answered = counted.Answered, Abandoned = counted.Abandoned }]
            : []);
}
