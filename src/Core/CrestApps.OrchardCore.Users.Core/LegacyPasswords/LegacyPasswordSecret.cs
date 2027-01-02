namespace CrestApps.OrchardCore.Users.Core.LegacyPasswords;

/// <summary>
/// What is protected of a password of another system.
/// </summary>
internal sealed class LegacyPasswordSecret
{
    /// <summary>
    /// Gets or sets the user it is for, so it can't be given to another one.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the hash, as the other system stored it.
    /// </summary>
    public string Hash { get; set; }

    /// <summary>
    /// Gets or sets what the other system may have added to the password. Each hash keeps its own, so they are gone with
    /// the last one.
    /// </summary>
    public string[] Peppers { get; set; }
}
