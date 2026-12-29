namespace CrestApps.OrchardCore.Users;

/// <summary>
/// A session that ended by itself, because it sat idle or lasted too long.
/// </summary>
/// <param name="UserId">The user identifier.</param>
/// <param name="ConnectionIds">The session's live connections on this server, which close with it.</param>
public sealed record LapsedSession(string UserId, IReadOnlyCollection<string> ConnectionIds);
