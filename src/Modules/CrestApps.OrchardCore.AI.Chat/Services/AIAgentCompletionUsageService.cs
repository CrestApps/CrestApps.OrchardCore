using CrestApps.Core;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Services;
using CrestApps.OrchardCore.AI.Core;

namespace CrestApps.OrchardCore.AI.Chat.Services;

/// <summary>
/// The usage service of CrestApps.Core, which notes on each record the AI agent that was running before it saves it.
/// </summary>
public sealed class AIAgentCompletionUsageService : IAICompletionUsageService
{
    private readonly DefaultAICompletionUsageService _usageService;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentCompletionUsageService"/> class.
    /// </summary>
    /// <param name="usageService">The usage service of CrestApps.Core, which saves the records.</param>
    public AIAgentCompletionUsageService(DefaultAICompletionUsageService usageService)
    {
        _usageService = usageService;
    }

    /// <inheritdoc/>
    public Task UsageRecordedAsync(AICompletionUsageRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (AIAgentUsageScope.Current is { } agent)
        {
            record.Put(agent);
        }

        return _usageService.UsageRecordedAsync(record, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<AICompletionUsageRecord>> GetAsync(DateTime? startDateUtc, DateTime? endDateUtc, CancellationToken cancellationToken = default)
        => _usageService.GetAsync(startDateUtc, endDateUtc, cancellationToken);
}
