using YesSql.Indexes;

namespace CrestApps.OrchardCore.Users.Core.LegacyPasswords;

/// <summary>
/// The users whose password is still the one of another system.
/// </summary>
public sealed class LegacyPasswordIndex : MapIndex
{
    /// <summary>
    /// Gets or sets when the hash is deleted, in UTC.
    /// </summary>
    public DateTime ExpiresUtc { get; set; }
}
