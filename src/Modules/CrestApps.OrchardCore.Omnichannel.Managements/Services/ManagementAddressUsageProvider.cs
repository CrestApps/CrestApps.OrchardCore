using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// What the CRM keeps of an address: the subject flows that take their calls, texts or e-mails on it, the activities
/// not worked yet that go out from it, and the new activity loads set to use it.
/// </summary>
internal sealed class ManagementAddressUsageProvider : IOmnichannelAddressUsageProvider
{
    private static readonly ActivityStatus[] _openStatuses =
    [
        ActivityStatus.NotStated,
        ActivityStatus.Scheduled,
        ActivityStatus.Pending,
        ActivityStatus.AwaitingAgentResponse,
        ActivityStatus.AwaitingCustomerAnswer,
        ActivityStatus.Reserved,
        ActivityStatus.Dialing,
        ActivityStatus.InProgress,
    ];

    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly ISession _session;
    private readonly ICatalog<OmnichannelActivityBatch> _batches;

    /// <summary>
    /// Initializes a new instance of the <see cref="ManagementAddressUsageProvider"/> class.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="session">The session.</param>
    /// <param name="batches">The activity loads.</param>
    public ManagementAddressUsageProvider(
        IContentDefinitionManager contentDefinitionManager,
        ISession session,
        ICatalog<OmnichannelActivityBatch> batches)
    {
        _contentDefinitionManager = contentDefinitionManager;
        _session = session;
        _batches = batches;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetUsesAsync(OmnichannelChannelEndpoint address, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);

        var uses = new List<string>();

        foreach (var type in await _contentDefinitionManager.ListTypeDefinitionsAsync())
        {
            var part = type.Parts.FirstOrDefault(entry => entry.PartDefinition.Name == nameof(OmnichannelSubjectPart));

            if (part is not null && string.Equals(part.GetSettings<OmnichannelSubjectPartSettings>().ChannelEndpointId, address.ItemId, StringComparison.Ordinal))
            {
                uses.Add($"the subject flow '{type.DisplayName}'");
            }
        }

        var openActivities = await _session.QueryIndex<OmnichannelActivityIndex>(index =>
                index.ChannelEndpointId == address.ItemId && index.Status.IsIn(_openStatuses),
                collection: OmnichannelConstants.CollectionName)
            .CountAsync(cancellationToken);

        if (openActivities > 0)
        {
            uses.Add($"{openActivities} activities not worked yet");
        }

        foreach (var batch in await _batches.GetAllAsync(cancellationToken))
        {
            if (batch.Status == OmnichannelActivityBatchStatus.New && string.Equals(batch.ChannelEndpointId, address.ItemId, StringComparison.Ordinal))
            {
                uses.Add($"the activity load '{batch.DisplayText}'");
            }
        }

        return uses;
    }
}
