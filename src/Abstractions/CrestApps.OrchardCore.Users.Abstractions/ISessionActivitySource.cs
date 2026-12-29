namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Knows of something a person does that no request shows, such as being on a phone call, so that the Session Policy
/// (<c>CrestApps.OrchardCore.Users.SessionPolicy</c>) doesn't end their session as idle in the meantime. It is asked only
/// once a session would end for that reason; the limit on how long a session lasts still applies.
/// </summary>
/// <remarks>
/// Answer from what the server knows, never from what a page left open repeats, and make sure that a record nobody
/// closed doesn't keep a session open. A person is active in all of their sessions.
/// </remarks>
public interface ISessionActivitySource
{
    /// <summary>
    /// Gets when the person was last active: now while what they do goes on, or when it ended.
    /// </summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="sinceUtc">When the session was last used, in UTC. Nothing before it matters.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The time in UTC, or <see langword="null"/> when they weren't active since.</returns>
    Task<DateTime?> GetLastActiveUtcAsync(string userId, DateTime sinceUtc, CancellationToken cancellationToken = default);
}
