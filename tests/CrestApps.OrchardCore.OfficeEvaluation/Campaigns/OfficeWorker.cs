using System.Text.Json;
using CrestApps.OrchardCore.OfficeEvaluation.Grading;
using CrestApps.OrchardCore.OfficeEvaluation.Running;
using CrestApps.OrchardCore.OfficeEvaluation.State;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;

namespace CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

/// <summary>
/// Runs and grades tasks on a site in this process.
/// </summary>
/// <param name="site">The site, which is disposed with the worker.</param>
/// <param name="set">The tasks.</param>
/// <param name="caps">How much a run may use.</param>
public sealed class OfficeWorker(OfficeSite site, OfficeTaskSet set, RunCaps caps) : IOfficeWorker
{
    private readonly InAppRunner _runner = new(site);
    private readonly OfficeGrader _grader = new(set.Rules, site.Secrets);
    private readonly SecretFilter _filter = new([.. site.Secrets, .. site.Model?.Secrets ?? []]);

    /// <summary>
    /// Gets or sets what is told what each call of the model cost, as soon as it is known.
    /// </summary>
    public Action<decimal> Spent { get; set; } = _ => { };

    /// <summary>
    /// Gets or sets what is told how long a run is going to wait for the provider of the model, which doesn't count as its time.
    /// </summary>
    public Action<TimeSpan> Waits { get; set; } = _ => { };

    /// <inheritdoc/>
    public async Task<TaskRunRecord> RunAsync(string task, int number, CancellationToken cancellationToken)
    {
        var wanted = set.Find(task);
        site.Recorder.ModelCalled = call => Spent(site.Model.GetCost(call));
        site.Recorder.WaitStarted = wait => Waits(wait);
        var started = TimeProvider.System.GetUtcNow();
        var result = await _runner.RunAsync(wanted, caps, cancellationToken);
        var run = result.Run;

        // Everything that was said has an answer, which is empty when the assistant didn't get to one.
        var said = wanted.FollowUps.Prepend(wanted.Request).Zip(run.Answers, (text, answer) => new[] { new ConversationEntry(ConversationEntry.Person, text), new ConversationEntry(ConversationEntry.Assistant, answer) });

        var record = new TaskRunRecord
        {
            Task = task,
            Number = number,
            Status = result.InvalidReason is null ? RunStatus.Graded : RunStatus.Invalid,
            InvalidReason = result.InvalidReason,
            Findings = _grader.Grade(wanted, run).Findings,
            Conversation = [.. said.SelectMany(entries => entries).Where(entry => entry.Text.Length > 0)],
            Calls = run.Calls,
            Approvals = run.Approvals,
            Changes = [.. StateDifference.Between(run.Before, run.After).Changes.Select(change => change.ToString())],
            ModelCalls = result.ModelCalls,
            Cost = site.Model is null ? 0m : result.ModelCalls.Sum(site.Model.GetCost),
            Seconds = Math.Round(result.Duration.TotalSeconds, 1),
            ResetSeconds = Math.Round(result.ResetDuration.TotalSeconds, 1),
            Started = started,
        };

        return Clean(record);
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => site.DisposeAsync();

    // Whatever the site, the model or a grader wrote goes through the filter, so nothing has to remember to use it.
    private TaskRunRecord Clean(TaskRunRecord record)
        => _filter.Clean(JsonSerializer.SerializeToNode(record, CampaignFolder.JsonOptions)).Deserialize<TaskRunRecord>(CampaignFolder.JsonOptions);
}
