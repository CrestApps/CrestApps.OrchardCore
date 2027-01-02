namespace CrestApps.OrchardCore.Consent.Grants;

/// <summary>
/// Reads a <see cref="ConsentGrant"/>.
/// </summary>
public static class ConsentGrantExtensions
{
    /// <summary>
    /// Returns whether the consent counts at a time.
    /// </summary>
    /// <param name="grant">The consent.</param>
    /// <param name="nowUtc">The time (UTC).</param>
    public static ConsentGrantState GetState(this ConsentGrant grant, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(grant);

        if (grant.RevokedUtc is not null)
        {
            return ConsentGrantState.Revoked;
        }

        return grant.EndsUtc is { } ends && ends <= nowUtc
            ? ConsentGrantState.Ended
            : ConsentGrantState.Active;
    }
}
