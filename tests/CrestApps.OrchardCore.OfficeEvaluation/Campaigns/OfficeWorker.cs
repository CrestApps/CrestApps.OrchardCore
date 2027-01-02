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

    /// <inheritdoc/>
    public async Task<TaskRunRecord> RunAsync(string task, int number, CancellationToken cancellationToken)
    {
        var wanted = set.Find(task);
        var result = await _runner.RunAsync(wanted, caps, cancellationToken);
        var run = result.Run;

        // Who spoke last is the assistant, unless the conversation broke off.
        var said = wanted.FollowUps.Prepend(wanted.Request).Take(Math.Max(1, run.Answers.Count + (run.Error is null && run.ReachedCap is null ? 0 : 1)));

        var record = new TaskRunRecord
        {
            Task = task,
            Number = number,
            Status = result.InvalidReason is null ? RunStatus.Graded : RunStatus.Invalid,
            InvalidReason = result.InvalidReason,
            Findings = _grader.Grade(wanted, run).Findings,
            Conversation = [.. said.SelectMany((text, index) => new[] { new ConversationEntry("person", text), index < run.Answers.Count ? new ConversationEntry("assistant", run.Answers[index]) : null }).Where(entry => entry is not null)],
            Calls = run.Calls,
            Approvals = run.Approvals,
            Changes = [.. StateDifference.Between(run.Before, run.After).Changes.Select(change => change.ToString())],
            ModelCalls = result.ModelCalls,
            Cost = site.Model is null ? 0m : result.ModelCalls.Sum(site.Model.GetCost),
            Seconds = Math.Round(result.Duration.TotalSeconds, 1),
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
