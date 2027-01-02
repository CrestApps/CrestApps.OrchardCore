namespace CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

/// <summary>
/// What a worker process is asked to do, one line of JSON each.
/// </summary>
/// <param name="Task">The id of the task.</param>
/// <param name="Number">Which run of the task it is.</param>
internal sealed record WorkerRequest(string Task, int Number);
