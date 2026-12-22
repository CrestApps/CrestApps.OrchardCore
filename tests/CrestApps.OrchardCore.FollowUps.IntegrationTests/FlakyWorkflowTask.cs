using System.Collections.Concurrent;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;

namespace CrestApps.OrchardCore.FollowUps.IntegrationTests;

/// <summary>
/// The workflow task that sends the steps of a kind without a handler: it fails the first time it runs about a record,
/// and works after that.
/// </summary>
public sealed class FlakyWorkflowTask : TaskActivity<FlakyWorkflowTask>
{
    /// <summary>
    /// The name of the kind whose steps the workflow sends.
    /// </summary>
    public const string Kind = "WorkflowFollowUp";

    private static readonly ConcurrentDictionary<string, int> _runs = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets how many times the task ran about a record.
    /// </summary>
    /// <param name="subjectId">The record's id.</param>
    /// <returns>The number of runs.</returns>
    public static int RunsAbout(string subjectId)
        => _runs.GetValueOrDefault(subjectId);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => new(nameof(FlakyWorkflowTask), "Flaky task");

    /// <inheritdoc/>
    public override LocalizedString Category => new("Tests", "Tests");

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(new LocalizedString("Done", "Done"))];

    /// <inheritdoc/>
    public override Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => _runs.AddOrUpdate((string)workflowContext.Input["SubjectId"], 1, (_, count) => count + 1) == 1
            ? throw new InvalidOperationException("The mail server is down.")
            : Task.FromResult<ActivityExecutionResult>(Outcome("Done"));
}
