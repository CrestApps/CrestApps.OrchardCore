using CrestApps.Core;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Waivers.Models;

namespace CrestApps.OrchardCore.Waivers.Core.Services;

/// <summary>
/// Removes who a waiver was sent for from a signature request that was never signed. Which waiver and which version it was
/// stays, on the request itself.
/// </summary>
internal sealed class WaiverSignatureRequestEraser : ISignatureRequestEraser
{
    /// <inheritdoc/>
    public Task EraseAsync(SignatureRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        request.Remove<WaiverSigningLinkMetadata>();

        return Task.CompletedTask;
    }
}
