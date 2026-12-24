using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// Makes an authorization active when its payer signs, and closes it when they decline or the request is revoked. It runs
/// again when it fails, and the service changes only an authorization that still waits.
/// </summary>
internal sealed class PaymentAuthorizationSignatureObserver : ISignatureObserver
{
    private readonly IPaymentAuthorizationService _authorizations;

    public PaymentAuthorizationSignatureObserver(IPaymentAuthorizationService authorizations)
    {
        _authorizations = authorizations;
    }

    /// <inheritdoc/>
    public Task SignedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
        => IsOurs(request) ? _authorizations.RecordAsync(request, cancellationToken) : Task.CompletedTask;

    /// <inheritdoc/>
    public Task DeclinedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
        => IsOurs(request) ? _authorizations.RecordNotSignedAsync(request, cancellationToken) : Task.CompletedTask;

    /// <inheritdoc/>
    public Task RevokedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
        => IsOurs(request) ? _authorizations.RecordNotSignedAsync(request, cancellationToken) : Task.CompletedTask;

    private static bool IsOurs(SignatureRequest request)
        => string.Equals(request?.Owner.Kind, PaymentAuthorizationsConstants.RecordKind, StringComparison.Ordinal);
}
