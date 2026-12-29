using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Tells a session that ended by itself, because it sat idle or lasted too long, from one the person or an administrator
/// ended. Both reject the sign-in cookie, and a module that reacts to the end of a session may treat them differently.
/// </summary>
public static class LapsedSessionHttpContextExtensions
{
    private static readonly object _lapsedKey = new();

    /// <summary>
    /// Records that the session of the request ended by itself. Called before the sign-in cookie is rejected.
    /// </summary>
    /// <param name="httpContext">The HTTP context.</param>
    /// <param name="session">The session.</param>
    public static void SetLapsedSession(this HttpContext httpContext, LapsedSession session)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(session);

        httpContext.Items[_lapsedKey] = session;
    }

    /// <summary>
    /// Gets the session of the request when it ended by itself.
    /// </summary>
    /// <param name="httpContext">The HTTP context.</param>
    /// <returns>The session, or <see langword="null"/> when it goes on or was ended by somebody.</returns>
    public static LapsedSession GetLapsedSession(this HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        return httpContext.Items.TryGetValue(_lapsedKey, out var session) ? session as LapsedSession : null;
    }
}
