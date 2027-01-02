using CrestApps.Core.Models;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.ContactCenter.SharedSkills;

/// <summary>
/// Writes the proficiencies of agents that aren't in step with the users' shared skills to them, a batch at a time: agents
/// that were never synced, and agents whose proficiencies changed without being synced.
/// </summary>
internal sealed class SharedAgentSkillsBackfill
{
    private const int PageSize = 200;
    private const int MaxScanned = 100_000;

    private readonly IAgentProfileStore _agentProfileStore;
    private readonly IContactCenterScopeExecutor _scopeExecutor;
    private readonly ILogger _logger;

    public SharedAgentSkillsBackfill(
        IAgentProfileStore agentProfileStore,
        IContactCenterScopeExecutor scopeExecutor,
        ILogger<SharedAgentSkillsBackfill> logger)
    {
        _agentProfileStore = agentProfileStore;
        _scopeExecutor = scopeExecutor;
        _logger = logger;
    }

    /// <summary>
    /// Pushes up to <paramref name="batchSize"/> agents that aren't in step with the catalog. One that fails is left for the
    /// next run, and keeps nothing of the others from being saved.
    /// </summary>
    /// <param name="batchSize">The most agents to push.</param>
    /// <param name="onError">Called with the error of an agent that failed, which is logged here.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many agents were pushed; 0 when every agent is done.</returns>
    public async Task<int> RunAsync(int batchSize, Action<Exception> onError = null, CancellationToken cancellationToken = default)
    {
        var pushed = 0;
        var failed = 0;

        for (var page = 1; (page - 1) * PageSize < MaxScanned && pushed < batchSize && failed < batchSize; page++)
        {
            var result = await _agentProfileStore.PageAsync(page, PageSize, new QueryContext(), cancellationToken);

            foreach (var profile in result.Entries)
            {
                if (pushed >= batchSize || failed >= batchSize)
                {
                    break;
                }

                if (string.IsNullOrEmpty(profile.UserId) || AgentSkillsSync.IsInStep(profile))
                {
                    continue;
                }

                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    // The runner reads the agent again, pushes the profile's skills and saves it marked as synced. That is
                    // committed here, so a conflict is this agent's failure.
                    await _scopeExecutor.ExecuteAsync(async services =>
                    {
                        await services.GetRequiredService<AgentSkillsSyncRunner>().RunAsync(profile.ItemId, cancellationToken);
                        await services.GetRequiredService<ISession>().SaveChangesAsync(CancellationToken.None);
                    });

                    pushed++;
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    failed++;
                    _logger.LogError(exception, "The skills of Contact Center agent '{AgentId}' couldn't be copied to the shared skill catalog. It is tried again.", profile.ItemId.SanitizeLogValue());
                    onError?.Invoke(exception);
                }
            }

            if (result.Entries.Count < PageSize)
            {
                break;
            }
        }

        return pushed;
    }
}
