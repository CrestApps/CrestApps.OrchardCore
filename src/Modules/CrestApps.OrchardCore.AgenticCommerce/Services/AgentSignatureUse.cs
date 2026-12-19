namespace CrestApps.OrchardCore.AgenticCommerce.Services;

/// <summary>
/// What <see cref="AgentSignatureReplayGuard"/> decided about a signature.
/// </summary>
public enum AgentSignatureUse
{
    /// <summary>
    /// The signature is new, or it came with this same request before.
    /// </summary>
    Accepted,

    /// <summary>
    /// The signature already came with another request.
    /// </summary>
    UsedElsewhere,

    /// <summary>
    /// Another request with the signature is being checked; try again.
    /// </summary>
    Busy,
}
