using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Users.AccessReview;

/// <summary>
/// A membership with its user's name and its source.
/// </summary>
/// <param name="Membership">The membership.</param>
/// <param name="UserName">The user's name.</param>
/// <param name="Source">The source that gave it.</param>
public sealed record AccessReviewMembershipRow(AccessReviewMembership Membership, string UserName, string Source);
