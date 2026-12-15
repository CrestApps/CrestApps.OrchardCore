namespace CrestApps.OrchardCore.Users;

/// <summary>
/// One membership of a user, as an <see cref="IAccessReviewSource"/> gives it to the access review.
/// </summary>
public sealed class AccessReviewMembership
{
    /// <summary>
    /// Gets or sets the user.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the kind of record the membership is in, such as <c>Team</c>, <c>Account</c> or <c>Project</c>.
    /// </summary>
    public string ScopeKind { get; set; }

    /// <summary>
    /// Gets or sets the record's id.
    /// </summary>
    public string ScopeId { get; set; }

    /// <summary>
    /// Gets or sets the record's name, as people know it.
    /// </summary>
    public string ScopeName { get; set; }

    /// <summary>
    /// Gets or sets what the user is in the record, such as <c>Member</c>, <c>Admin</c> or <c>Manager</c>.
    /// </summary>
    public string Role { get; set; }
}
