using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using Microsoft.Extensions.DependencyInjection;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// Lets one carrier carry the rows of a source, as a run does.
/// </summary>
internal static class MoodleCarrying
{
    /// <summary>
    /// Carries the rows and gives their outcomes, as "id:outcome:reason".
    /// </summary>
    public static async Task<IReadOnlyList<string>> CarryAsync(IServiceProvider services, string kind, IMoodleRecordSource source, IDictionary<string, string> answers = null, bool isDryRun = false, IEnumerable<string> only = null, string userId = null, string runId = null, string sourceId = null)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        source = (source as StubRecordSource)?.Reopen() ?? source;

        var carrier = services.GetServices<IMoodleRecordCarrier>().Single(carrier => carrier.Kind == kind);
        var run = new ImportRun { ItemId = runId ?? "run-" + Guid.NewGuid().ToString("N")[..8], SourceSystem = source.SiteKey, IsDryRun = isDryRun, UserId = userId };
        var ledger = services.GetRequiredService<IImportLedger>();
        var context = new MoodleCarryContext(run, source, new MoodleAnswers { Values = answers ?? new Dictionary<string, string>() }, ledger) { SourceId = sourceId };
        var records = new List<MoodleRecord>();

        if (!carrier.CanRead(source))
        {
            return [];
        }

        await foreach (var record in carrier.ReadAsync(context, cancellationToken))
        {
            if (only is null || only.Contains(record.Id))
            {
                records.Add(record);
            }
        }

        var plans = new List<MoodleCarryPlan>();

        foreach (var batch in records.Chunk(carrier.BatchSize > 0 ? carrier.BatchSize : Math.Max(1, records.Count)))
        {
            var planned = await carrier.PlanAsync(context, batch, cancellationToken);

            plans.AddRange(planned);

            if (!isDryRun)
            {
                await carrier.CarryAsync(context, planned, cancellationToken);
            }

            await ledger.RecordAsync(run, [.. planned.SelectMany(plan => plan.Parts.Select(part => part.Plan.ToResult(run, part.Kind)).Prepend(plan.ToResult(run, kind)))], cancellationToken);
            await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
        }

        return [.. plans.Select(plan => $"{plan.Record.Id}:{plan.Outcome}:{plan.Reason?.Code}".TrimEnd(':'))];
    }
}
