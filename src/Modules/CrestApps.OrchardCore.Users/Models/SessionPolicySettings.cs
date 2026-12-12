namespace CrestApps.OrchardCore.Users.Models;

/// <summary>
/// The session and sign-in policy of the site: how long a session may sit idle, how long it may last at all, and who
/// must sign in with two factors.
/// </summary>
public sealed class SessionPolicySettings
{
    /// <summary>
    /// The most minutes a session may sit idle.
    /// </summary>
    public const int MaxIdleMinutes = 24 * 60;

    /// <summary>
    /// The most hours a session may last.
    /// </summary>
    public const int MaxAbsoluteHours = 30 * 24;

    /// <summary>
    /// Gets or sets the minutes without a request after which a person signs in again; 0 for no limit.
    /// </summary>
    public int IdleMinutes { get; set; }

    /// <summary>
    /// Gets or sets the hours after signing in after which a person signs in again, however active; 0 for no limit.
    /// </summary>
    public int AbsoluteHours { get; set; }

    /// <summary>
    /// Gets or sets the names of the permissions whose holders must sign in with two factors.
    /// </summary>
    public List<string> TwoFactorPermissions { get; set; } = [];

    /// <summary>
    /// Gets or sets the names of the roles whose members must sign in with two factors.
    /// </summary>
    public List<string> TwoFactorRoles { get; set; } = [];
}
