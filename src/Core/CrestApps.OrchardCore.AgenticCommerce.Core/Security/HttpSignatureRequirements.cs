namespace CrestApps.OrchardCore.AgenticCommerce.Core.Security;

/// <summary>
/// What a verifier requires of a request signature beyond a valid signature: the components it must cover, and the
/// clock its <c>created</c> and <c>expires</c> parameters are checked against when the signer sends them.
/// </summary>
public sealed class HttpSignatureRequirements
{
    /// <summary>
    /// Gets the component identifiers the signature must cover, in any order.
    /// </summary>
    public IReadOnlyList<string> RequiredComponents { get; init; } = [];

    /// <summary>
    /// Gets the current time, or <see langword="null"/> to skip the <c>created</c> and <c>expires</c> checks.
    /// </summary>
    public DateTimeOffset? Now { get; init; }

    /// <summary>
    /// Gets how far a <c>created</c> time may be from <see cref="Now"/>, either way.
    /// </summary>
    public TimeSpan MaxClockSkew { get; init; } = TimeSpan.FromMinutes(5);
}
