using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Only someone who manages payment authorizations revokes the signature request of one or makes a new link for it, also
/// from the pages of Signatures, and a link shown there is written down on the authorization.
/// </summary>
internal sealed class PaymentAuthorizationSignatureOwnerProvider : ISignatureOwnerProvider
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IPaymentAuthorizationService _authorizations;

    public PaymentAuthorizationSignatureOwnerProvider(
        IAuthorizationService authorizationService,
        IPaymentAuthorizationService authorizations)
    {
        _authorizationService = authorizationService;
        _authorizations = authorizations;
    }

    /// <inheritdoc/>
    public string OwnerKind => PaymentAuthorizationsConstants.RecordKind;

    /// <inheritdoc/>
    public async Task<bool> CanManageAsync(ClaimsPrincipal user, RecordRef owner, CancellationToken cancellationToken = default)
        => user?.Identity?.IsAuthenticated == true
            && await _authorizationService.AuthorizeAsync(user, PaymentAuthorizationsPermissions.ManagePaymentAuthorizations);

    /// <inheritdoc/>
    public Task LinkShownAsync(SignatureRequest request, string userId, CancellationToken cancellationToken = default)
        => _authorizations.RecordLinkShownAsync(request.Owner.Id, userId, cancellationToken);
}
