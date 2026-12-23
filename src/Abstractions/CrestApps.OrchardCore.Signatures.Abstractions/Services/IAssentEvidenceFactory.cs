using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Signatures.Services;

/// <summary>
/// Turns what a module knows when a person signs or agrees into the shared <see cref="AssentEvidence"/>: it stamps the
/// time, hashes the document text, keeps the network address the way the Signatures settings say, trims the user agent
/// and fills in the site's consent text. Every module that records a signature or an assent goes through it, so there
/// is one implementation of the evidence.
/// </summary>
public interface IAssentEvidenceFactory
{
    /// <summary>
    /// Makes the evidence of an assent.
    /// </summary>
    /// <param name="capture">What the module knows.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The evidence.</returns>
    Task<AssentEvidence> CreateAsync(AssentCapture capture, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the consent text shown above a signature, and its version, from the Signatures settings.
    /// </summary>
    /// <returns>The text and its version.</returns>
    Task<(string Text, int Version)> GetConsentTextAsync();

    /// <summary>
    /// Returns the network address the evidence keeps, when it was kept as it is or encrypted.
    /// </summary>
    /// <param name="evidence">The evidence.</param>
    /// <returns>The address, or <see langword="null"/> when it was hashed or not kept.</returns>
    string RevealAddress(AssentEvidence evidence);
}
