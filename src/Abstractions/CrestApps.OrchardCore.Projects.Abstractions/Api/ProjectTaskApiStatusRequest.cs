namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// The body of <c>POST api/projects/v1/projects/{projectId}/tasks/{taskId}/status</c>.
/// </summary>
public sealed class ProjectTaskApiStatusRequest
{
    /// <summary>
    /// Gets or sets the status: NotStarted, InProgress, Blocked, Completed or Cancelled.
    /// </summary>
    public string Status { get; set; }
}
