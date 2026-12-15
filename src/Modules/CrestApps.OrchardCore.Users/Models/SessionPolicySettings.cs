namespace CrestApps.OrchardCore.Users.Models;

/// <summary>
/// The session and sign-in policy of the site: how long a session may sit idle, how long it may last at all, who must
/// sign in with two factors, how long a password must be, and how many failed sign-ins lock an account out.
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
    /// The longest minimum password length the policy accepts.
    /// </summary>
    public const int MaxPasswordLength = 128;

    /// <summary>
    /// The most failed sign-ins the policy accepts before a lockout.
    /// </summary>
    public const int FailedSignInsLimit = 100;

    /// <summary>
    /// The longest lockout the policy accepts, in minutes.
    /// </summary>
    public const int MaxLockoutMinutes = 24 * 60;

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

    /// <summary>
    /// Gets or sets the fewest characters a new password may have; 0 keeps ASP.NET Core Identity's default.
    /// </summary>
    public int PasswordMinLength { get; set; }

    /// <summary>
    /// Gets or sets the fewest different characters a new password must have; 0 keeps ASP.NET Core Identity's default.
    /// </summary>
    public int PasswordMinUniqueChars { get; set; }

    /// <summary>
    /// Gets or sets how many failed sign-ins in a row are allowed before the next one locks an account out (Identity's
    /// MaxFailedAccessAttempts; Orchard Core's user store counts one behind); 0 keeps ASP.NET Core Identity's default.
    /// </summary>
    public int MaxFailedSignIns { get; set; }

    /// <summary>
    /// Gets or sets how many minutes a locked-out account stays locked; 0 keeps ASP.NET Core Identity's default.
    /// </summary>
    public int LockoutMinutes { get; set; }
}
