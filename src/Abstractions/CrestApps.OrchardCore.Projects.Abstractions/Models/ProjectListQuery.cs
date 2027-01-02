namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A page of projects.
/// </summary>
public sealed class ProjectListQuery
{
    /// <summary>
    /// Gets or sets a text the number or name contains.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the status, or <see langword="null"/> for any.
    /// </summary>
    public ProjectStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets the account, or <see langword="null"/> for any.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the manager, or <see langword="null"/> for any.
    /// </summary>
    public string ManagerUserId { get; set; }

    /// <summary>
    /// Gets or sets how many to skip.
    /// </summary>
    public int Skip { get; set; }

    /// <summary>
    /// Gets or sets how many to take, at most 200.
    /// </summary>
    public int Take { get; set; } = 50;
}
