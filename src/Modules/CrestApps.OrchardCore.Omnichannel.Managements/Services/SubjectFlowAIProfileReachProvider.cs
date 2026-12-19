using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// An inbound subject flow whose AI profile answers conversations puts that profile in front of anyone who texts, calls
/// or writes to the channel, signed in or not.
/// </summary>
internal sealed class SubjectFlowAIProfileReachProvider : IAIProfileReachProvider
{
    private readonly ISubjectFlowSettingsService _subjectFlowSettingsService;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubjectFlowAIProfileReachProvider"/> class.
    /// </summary>
    /// <param name="subjectFlowSettingsService">The subject flow settings.</param>
    public SubjectFlowAIProfileReachProvider(ISubjectFlowSettingsService subjectFlowSettingsService)
    {
        _subjectFlowSettingsService = subjectFlowSettingsService;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetReachAsync(AIProfile profile, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(profile?.ItemId))
        {
            return [];
        }

        var flows = await _subjectFlowSettingsService.GetConfiguredFlowSettingsAsync(cancellationToken);

        return flows
            .Where(flow => flow.Direction == SubjectDirection.Inbound &&
                string.Equals(flow.ProfileId, profile.ItemId, StringComparison.Ordinal))
            .Select(flow => $"it answers inbound {flow.Channel ?? "omnichannel"} conversations of the subject '{flow.SubjectContentType}', which anyone may start")
            .ToList();
    }
}
