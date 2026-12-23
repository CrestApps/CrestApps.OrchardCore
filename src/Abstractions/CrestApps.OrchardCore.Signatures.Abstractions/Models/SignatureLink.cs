namespace CrestApps.OrchardCore.Signatures.Models;

/// <summary>
/// The request a signing link names and what the link opens.
/// </summary>
public sealed class SignatureLink
{
    /// <summary>
    /// Gets the request, or <see langword="null"/> when the link is <see cref="SignatureLinkState.Invalid"/>.
    /// </summary>
    public SignatureRequest Request { get; init; }

    /// <summary>
    /// Gets what the link opens.
    /// </summary>
    public SignatureLinkState State { get; init; }
}
