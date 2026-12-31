namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Whether the site has a secret token, and can still show it.
/// </summary>
public enum StoredTokenStatus
{
    /// <summary>
    /// There is no token.
    /// </summary>
    None,

    /// <summary>
    /// There is a token, and the site can show it.
    /// </summary>
    Readable,

    /// <summary>
    /// There is a token and it works, but the site can't show it: the data protection keys it was protected with are gone.
    /// </summary>
    Unreadable,
}
