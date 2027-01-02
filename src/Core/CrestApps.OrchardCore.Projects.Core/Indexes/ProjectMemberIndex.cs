using YesSql.Indexes;

namespace CrestApps.OrchardCore.Projects.Core.Indexes;

/// <summary>
/// One row per person who may see a project as its manager or a member of its team, for the scope filter.
/// </summary>
public sealed class ProjectMemberIndex : MapIndex
{
    /// <summary>Gets or sets the project.</summary>
    public string ProjectId { get; set; }

    /// <summary>Gets or sets the user.</summary>
    public string UserId { get; set; }
}
