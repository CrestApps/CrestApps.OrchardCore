using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Tells a session that ended by itself, because it sat idle or lasted too long, from one the person or an administrator
/// ended. Both reject the sign-in cookie, and a module that reacts to the end of a session may treat them differently.
/// </summary>
public static class SessionLapseHttpContextExtensions
{
    private static readonly object _lapsedKey = new();

    /// <summary>
    /// Records that the session of the request ended by itself. Called before the sign-in cookie is rejected.
    /// </summary>
    /// <param name="httpContext">The HTTP context.</param>
    public static void SetSessionLapsed(this HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        httpContext.Items[_lapsedKey] = true;
    }

    /// <summary>
    /// Gets whether the session of the request ended by itself.
    /// </summary>
    /// <param name="httpContext">The HTTP context.</param>
    /// <returns><see langword="true"/> when the session sat idle or lasted too long.</returns>
    public static bool HasSessionLapsed(this HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        return httpContext.Items.ContainsKey(_lapsedKey);
    }
}
