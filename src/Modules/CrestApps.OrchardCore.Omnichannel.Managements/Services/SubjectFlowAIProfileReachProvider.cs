using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// An inbound subject flow whose AI profile answers conversations puts that profile in front of anyone who texts, calls
/// or writes to the channel, signed in or not. An outbound flow, or an outbound campaign's activity batch, puts it in
/// front of whoever answers, who is not signed in either.
/// </summary>
internal sealed class SubjectFlowAIProfileReachProvider : IAIProfileReachProvider
{
    private readonly ISubjectFlowSettingsService _subjectFlowSettingsService;
    private readonly ICatalogManager<OmnichannelActivityBatch> _batchManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubjectFlowAIProfileReachProvider"/> class.
    /// </summary>
    /// <param name="subjectFlowSettingsService">The subject flow settings.</param>
    /// <param name="batchManager">The activity batches.</param>
    public SubjectFlowAIProfileReachProvider(
        ISubjectFlowSettingsService subjectFlowSettingsService,
        ICatalogManager<OmnichannelActivityBatch> batchManager)
    {
        _subjectFlowSettingsService = subjectFlowSettingsService;
        _batchManager = batchManager;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetReachAsync(AIProfile profile, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(profile?.ItemId))
        {
            return [];
        }

        var flows = await _subjectFlowSettingsService.GetConfiguredFlowSettingsAsync(cancellationToken);

        var reasons = flows
            .Where(flow => string.Equals(flow.ProfileId, profile.ItemId, StringComparison.Ordinal))
            .Select(flow => flow.Direction == SubjectDirection.Inbound
                ? $"it answers inbound {flow.Channel ?? "omnichannel"} conversations of the subject '{flow.SubjectContentType}', which anyone may start"
                : $"it holds outbound {flow.Channel ?? "omnichannel"} conversations of the subject '{flow.SubjectContentType}' with people who are not signed in")
            .ToList();

        // An outbound campaign's batch talks with whoever answers, who is not signed in.
        reasons.AddRange((await _batchManager.GetAllAsync(cancellationToken))
            .Where(batch => string.Equals(batch.AIProfileId, profile.ItemId, StringComparison.Ordinal))
            .Select(batch => $"the activity batch '{batch.DisplayText}' contacts people with it, who are not signed in"));

        return reasons;
    }
}
