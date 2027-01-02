namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Lists the memberships a module keeps that widen what a user may see or do beyond their roles, such as a team, an
/// account the user belongs to or a project they manage, for the access review. Register one with
/// <c>services.AddScoped&lt;IAccessReviewSource, MySource&gt;()</c> in the module that owns the memberships.
/// </summary>
public interface IAccessReviewSource
{
    /// <summary>
    /// Gets the source's name, shown in the review, such as <c>Teams</c> or <c>Projects</c>.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Lists the memberships of some users. The review asks a page of users at a time.
    /// </summary>
    /// <param name="userIds">The users.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The users' memberships, in any order.</returns>
    Task<IReadOnlyList<AccessReviewMembership>> ListAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default);
}
