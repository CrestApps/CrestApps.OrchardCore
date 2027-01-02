namespace CrestApps.OrchardCore.Users.Core.LegacyPasswords;

/// <summary>
/// How long passwords of another system are kept, bound from <c>CrestApps:Users:LegacyPasswords</c>.
/// </summary>
public sealed class LegacyPasswordOptions
{
    /// <summary>
    /// Gets or sets how long a person can sign in for the first time with the password of the other system. After it the
    /// hash is deleted, and the person sets a new password or signs in with a code.
    /// </summary>
    public TimeSpan Lifetime { get; set; } = TimeSpan.FromDays(90);
}
