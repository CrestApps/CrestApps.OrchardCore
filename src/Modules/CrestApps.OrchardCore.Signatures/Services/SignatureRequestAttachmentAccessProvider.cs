using System.Security.Claims;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Signatures.Services;

/// <summary>
/// Who may read the signed copy a signature request keeps: people who may view signature requests and, when the kind of
/// the record signed says who may read its files, may read those too. No one attaches or deletes a file of a request: the
/// signed copy is evidence, made once by the site. The signer downloads it from the signing page instead.
/// </summary>
internal sealed class SignatureRequestAttachmentAccessProvider : IAttachmentAccessProvider
{
    private readonly ISignatureRequestService _requests;
    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _services;

    public SignatureRequestAttachmentAccessProvider(
        ISignatureRequestService requests,
        IAuthorizationService authorizationService,
        IServiceProvider services)
    {
        _requests = requests;
        _authorizationService = authorizationService;
        _services = services;
    }

    /// <inheritdoc/>
    public string OwnerKind => SignaturesConstants.RecordKind;

    /// <inheritdoc/>
    public async Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef owner, CancellationToken cancellationToken = default)
    {
        if (user?.Identity?.IsAuthenticated != true
            || !await _authorizationService.AuthorizeAsync(user, SignaturesPermissions.ViewSignatureRequests)
            || await _requests.FindAsync(owner.Id, cancellationToken) is not { } request)
        {
            return false;
        }

        // Read here rather than injected: this provider is one of them.
        var signed = _services.GetServices<IAttachmentAccessProvider>()
            .FirstOrDefault(provider => string.Equals(provider.OwnerKind, request.Owner.Kind, StringComparison.Ordinal));

        return signed is null
            || ReferenceEquals(signed, this)
            || await signed.CanViewAsync(user, request.Owner, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<bool> CanManageAsync(ClaimsPrincipal user, RecordRef owner, CancellationToken cancellationToken = default)
        => Task.FromResult(false);
}
