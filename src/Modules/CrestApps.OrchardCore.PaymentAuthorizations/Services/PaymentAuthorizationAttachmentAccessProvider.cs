using System.Security.Claims;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Who may read the files of an authorization. Signatures asks it before it serves the signed copy, so staff who may see
/// signature requests see this one's only when they may see payment authorizations too.
/// </summary>
internal sealed class PaymentAuthorizationAttachmentAccessProvider : IAttachmentAccessProvider
{
    private readonly IAuthorizationService _authorizationService;

    public PaymentAuthorizationAttachmentAccessProvider(IAuthorizationService authorizationService)
    {
        _authorizationService = authorizationService;
    }

    /// <inheritdoc/>
    public string OwnerKind => PaymentAuthorizationsConstants.RecordKind;

    /// <inheritdoc/>
    public async Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef owner, CancellationToken cancellationToken = default)
        => user?.Identity?.IsAuthenticated == true
            && await _authorizationService.AuthorizeAsync(user, PaymentAuthorizationsPermissions.ViewPaymentAuthorizations);

    /// <inheritdoc/>
    public Task<bool> CanManageAsync(ClaimsPrincipal user, RecordRef owner, CancellationToken cancellationToken = default)
        => Task.FromResult(false);
}
