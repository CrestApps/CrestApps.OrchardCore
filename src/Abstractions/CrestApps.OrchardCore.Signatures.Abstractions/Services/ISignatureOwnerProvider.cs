using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Signatures.Services;

/// <summary>
/// Lets the module that owns a kind of record have its say on the admin pages of the signature requests of those records.
/// Optional: without one, the permissions of Signatures decide alone.
/// </summary>
public interface ISignatureOwnerProvider
{
    /// <summary>
    /// Gets the kind of record this provider answers for.
    /// </summary>
    string OwnerKind { get; }

    /// <summary>
    /// Gets whether a user may revoke a signature request of a record or make a new link for it. It is asked on top of the
    /// permission to manage signature requests, never instead of it.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="owner">The record.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    Task<bool> CanManageAsync(ClaimsPrincipal user, RecordRef owner, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells the owner that a signing link is about to be shown to a member of staff, because it was not e-mailed. The link
    /// isn't shown when this throws.
    /// </summary>
    /// <param name="request">The signature request.</param>
    /// <param name="userId">The user the link is shown to.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when it is written down.</returns>
    Task LinkShownAsync(SignatureRequest request, string userId, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
