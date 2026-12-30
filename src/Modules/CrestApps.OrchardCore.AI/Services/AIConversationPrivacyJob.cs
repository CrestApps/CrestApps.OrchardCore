using CrestApps.Core.AI.Chat.Privacy;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Documents;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Services;

/// <summary>
/// Applies each AI profile's storage mode to its conversations once they have ended, and deletes conversations past
/// the profile's retention.
/// </summary>
public sealed class AIConversationPrivacyJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AIConversationPrivacy";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <inheritdoc/>
    protected override string LockName => AIConversationJobLocks.Conversations;

    /// <inheritdoc/>
    protected override TimeSpan LockTimeout => AIConversationJobLocks.Timeout;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AIConversationPrivacyJob>("AI conversation privacy");
        job.Description = LocalizationSource.Create<AIConversationPrivacyJob>("Redacts or strips ended AI conversations as their profile's storage mode says, and deletes conversations past its retention.");
        job.Schedule = "*/10 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => DoWorkCoreAsync(run, serviceProvider, cancellationToken);

    private static async Task DoWorkCoreAsync(MeasuredTaskRun run, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var profileManager = serviceProvider.GetRequiredService<IAIProfileManager>();
        var privacy = serviceProvider.GetRequiredService<AIConversationPrivacyService>();
        var stateManager = serviceProvider.GetRequiredService<IDocumentManager<AIConversationPrivacyState>>();
        var storeCommitter = serviceProvider.GetRequiredService<IStoreCommitter>();

        var state = await stateManager.GetOrCreateMutableAsync();
        var stateChanged = false;

        foreach (var profile in await profileManager.GetAsync(AIProfileType.Chat, cancellationToken))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            DateTime? cursor = state.Cursors.TryGetValue(profile.ItemId, out var saved) ? saved : null;

            var result = await privacy.ProcessAsync(profile, cursor, cancellationToken);

            // Conversations redacted or stripped by the storage mode, and conversations deleted past the retention.
            run.AddItems(result.Applied, "applied");
            run.AddItems(result.Deleted, "deleted");

            if (result.Cursor is null)
            {
                // Turning a mode on later starts from then, not from the conversations kept before.
                stateChanged |= state.Cursors.Remove(profile.ItemId);
            }
            else if (result.Cursor != cursor)
            {
                state.Cursors[profile.ItemId] = result.Cursor.Value;
                stateChanged = true;
            }
        }

        if (stateChanged)
        {
            await stateManager.UpdateAsync(state);
        }

        await storeCommitter.CommitAsync(cancellationToken);

        if (run.Items.Count == 0)
        {
            run.Skip();
        }
    }
}
