namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// A person on a project.
/// </summary>
public sealed class ProjectApiMember
{
    public string UserId { get; init; }

    public string WorkRoleId { get; init; }
}
