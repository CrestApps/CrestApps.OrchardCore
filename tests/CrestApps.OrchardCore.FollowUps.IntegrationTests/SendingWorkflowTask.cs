using System.Collections.Concurrent;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;

namespace CrestApps.OrchardCore.FollowUps.IntegrationTests;

/// <summary>
/// A workflow task that counts what it sent about each record, and always fails when it is told to.
/// </summary>
public sealed class SendingWorkflowTask : TaskActivity<SendingWorkflowTask>
{
    /// <summary>
    /// The name of the kind whose steps two workflows send.
    /// </summary>
    public const string Kind = "TwoWorkflowsFollowUp";

    private static readonly ConcurrentDictionary<string, int> _runs = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the name its runs are counted under.
    /// </summary>
    public string Label
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets whether it fails.
    /// </summary>
    public bool Fails
    {
        get => GetProperty<bool>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets how many times a task ran about a record.
    /// </summary>
    /// <param name="label">The task's name.</param>
    /// <param name="subjectId">The record's id.</param>
    /// <returns>The number of runs.</returns>
    public static int Runs(string label, string subjectId)
        => _runs.GetValueOrDefault($"{label}:{subjectId}");

    /// <inheritdoc/>
    public override LocalizedString DisplayText => new(nameof(SendingWorkflowTask), "Sending task");

    /// <inheritdoc/>
    public override LocalizedString Category => new("Tests", "Tests");

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(new LocalizedString("Done", "Done"))];

    /// <inheritdoc/>
    public override Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        _runs.AddOrUpdate($"{Label}:{workflowContext.Input["SubjectId"]}", 1, (_, count) => count + 1);

        return Fails
            ? throw new InvalidOperationException("The mail server is down.")
            : Task.FromResult<ActivityExecutionResult>(Outcome("Done"));
    }
}
