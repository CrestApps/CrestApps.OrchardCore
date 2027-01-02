using System.Globalization;
using CrestApps.OrchardCore.Users.Models;
using Microsoft.AspNetCore.Authentication;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// What the session policy decides about a session.
/// </summary>
internal enum SessionPolicyDecision
{
    /// <summary>The session goes on as it is.</summary>
    Continue,

    /// <summary>The session goes on, and its last activity is recorded.</summary>
    Touch,

    /// <summary>The session sat idle too long; the person signs in again.</summary>
    Idle,

    /// <summary>The session lasted too long; the person signs in again.</summary>
    Expired,
}

/// <summary>
/// The session limits of <see cref="SessionPolicySettings"/>, kept in the authentication cookie's properties: when the
/// person signed in, which a sliding cookie's renewal does not move, and when the session was last used.
/// </summary>
internal static class SessionPolicy
{
    /// <summary>
    /// The property that holds when the person signed in.
    /// </summary>
    public const string SignedInKey = ".crestapps.signedIn";

    /// <summary>
    /// The property that holds when the session was last used.
    /// </summary>
    public const string LastSeenKey = ".crestapps.lastSeen";

    // The last activity is written at most once a minute, so the cookie is not re-issued on every request.
    private static readonly TimeSpan _maxTouchInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Decides what happens to a session.
    /// </summary>
    /// <param name="settings">The policy.</param>
    /// <param name="now">The current time.</param>
    /// <param name="signedIn">When the person signed in.</param>
    /// <param name="lastSeen">When the session was last used.</param>
    public static SessionPolicyDecision Evaluate(SessionPolicySettings settings, DateTimeOffset now, DateTimeOffset signedIn, DateTimeOffset lastSeen)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.AbsoluteHours > 0 && now - signedIn > TimeSpan.FromHours(settings.AbsoluteHours))
        {
            return SessionPolicyDecision.Expired;
        }

        if (settings.IdleMinutes > 0 && now - lastSeen > TimeSpan.FromMinutes(settings.IdleMinutes))
        {
            return SessionPolicyDecision.Idle;
        }

        // More often with a short idle limit: what a person did since the last activity that was written would otherwise
        // be lost, and their session would end although they never stopped.
        var idleQuarter = TimeSpan.FromMinutes(settings.IdleMinutes) / 4;
        var touchInterval = idleQuarter > TimeSpan.Zero && idleQuarter < _maxTouchInterval ? idleQuarter : _maxTouchInterval;

        return now - lastSeen >= touchInterval ? SessionPolicyDecision.Touch : SessionPolicyDecision.Continue;
    }

    /// <summary>
    /// Gets when a session ends unless it is used again, or <see langword="null"/> when the policy sets no limit.
    /// </summary>
    /// <param name="settings">The policy.</param>
    /// <param name="signedIn">When the person signed in.</param>
    /// <param name="lastSeen">When the session was last used.</param>
    public static DateTimeOffset? GetEnd(SessionPolicySettings settings, DateTimeOffset signedIn, DateTimeOffset lastSeen)
    {
        ArgumentNullException.ThrowIfNull(settings);

        DateTimeOffset? idle = settings.IdleMinutes > 0 ? lastSeen.AddMinutes(settings.IdleMinutes) : null;
        DateTimeOffset? expired = settings.AbsoluteHours > 0 ? signedIn.AddHours(settings.AbsoluteHours) : null;

        return idle < expired || expired is null ? idle : expired;
    }

    /// <summary>
    /// Reads a time the policy keeps in the cookie's properties.
    /// </summary>
    /// <param name="properties">The properties.</param>
    /// <param name="key">The property.</param>
    public static DateTimeOffset? Read(AuthenticationProperties properties, string key)
        => properties?.Items.TryGetValue(key, out var value) == true &&
            DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time)
            ? time
            : null;

    /// <summary>
    /// Writes a time the policy keeps in the cookie's properties.
    /// </summary>
    /// <param name="properties">The properties.</param>
    /// <param name="key">The property.</param>
    /// <param name="time">The time.</param>
    public static void Write(AuthenticationProperties properties, string key, DateTimeOffset time)
        => properties.Items[key] = time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
}
