using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users.Models;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Users.AccessReview;

/// <summary>
/// A user with what the review adds to them.
/// </summary>
/// <param name="User">The user.</param>
/// <param name="LastSignInUtc">When they last signed in, in UTC, when known.</param>
/// <param name="Grants">The roles a source granted them.</param>
public sealed record AccessReviewUserRow(User User, DateTime? LastSignInUtc, IReadOnlyList<RoleGrant> Grants);
