using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Migrations;
using CrestApps.OrchardCore.Omnichannel.Managements.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Documents;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using YesSql;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Jobs;

/// <summary>
/// Records the file imports made before leads recorded them on the leads they wrote, so the activity load's
/// <b>Imported file</b> filter lists them, a few thousand leads a minute until every lead has been read.
/// </summary>
/// <remarks>
/// This used to run once while the tenant activated. On a large tenant it outlived the command timeout and the step
/// was recorded anyway, so the filter never listed any file imported before it shipped. Run here, it holds up
/// nothing, and the cursor kept in <see cref="OmnichannelBackfillState"/> lets it resume after a restart.
/// </remarks>
public sealed class LeadImportBackfillJob : OneTimeJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "LeadImportBackfill";

    internal const string BackfillName = "LeadImports";

    // Each page reads five hundred index rows, so a run reads at most ten thousand leads.
    private const int PagesPerRun = 20;

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <inheritdoc/>
    protected override string JobName => Name;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<LeadImportBackfillJob>("Omnichannel lead import backfill");
        job.Description = LocalizationSource.Create<LeadImportBackfillJob>("Records past file imports on the leads they wrote, so activity loads can filter by imported file.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task<bool> ExecuteBatchAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var state = await serviceProvider.GetRequiredService<IDocumentManager<OmnichannelBackfillState>>().GetOrCreateImmutableAsync();

        if (state.Completed.Contains(BackfillName))
        {
            return true;
        }

        var definitions = await serviceProvider.GetRequiredService<IContentDefinitionManager>().ListTypeDefinitionsAsync();
        var leadTypes = definitions
            .Where(definition => OmnichannelRecordKinds.HasPart(definition, OmnichannelConstants.ContentParts.Lead))
            .Select(definition => definition.Name)
            .ToArray();

        var step = await LeadImportBackfill.RunStepAsync(
            serviceProvider.GetRequiredService<IStore>(),
            leadTypes,
            state.Cursors.GetValueOrDefault(BackfillName),
            PagesPerRun,
            serviceProvider.GetRequiredService<ILogger<LeadImportBackfillJob>>(),
            cancellationToken);

        run.AddItems(step.Recorded, "recorded");
        if (!step.Completed)
        {
            // The run read its pages and stopped; the leads after its cursor wait for the next run.
            run.BudgetExceeded();
        }

        await serviceProvider.UpdateBackfillStateAsync<OmnichannelBackfillState>(saved =>
        {
            if (step.Completed)
            {
                saved.Completed.Add(BackfillName);
                saved.Cursors.Remove(BackfillName);
            }
            else
            {
                saved.Cursors[BackfillName] = step.Cursor;
            }
        });

        return step.Completed;
    }
}
