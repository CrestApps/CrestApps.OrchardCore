using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.PaymentAuthorizations.IntegrationTests;

/// <summary>
/// The signature requests something goes wrong with on purpose.
/// </summary>
public sealed class SignatureRequestFaults
{
    /// <summary>
    /// Gets or sets the request that can't be revoked.
    /// </summary>
    public string RevokeFailsFor { get; set; }

    /// <summary>
    /// Gets or sets the request that can't be read.
    /// </summary>
    public string FindFailsFor { get; set; }

    /// <summary>
    /// Gets or sets the request a link shown to staff can't be written down for.
    /// </summary>
    public string LinkShownFailsFor { get; set; }
}

/// <summary>
/// Fails to write down that a link was shown where a test says so, as when the payer is being charged at that moment.
/// </summary>
public sealed class FaultySignatureOwner : ISignatureOwnerProvider
{
    private readonly SignatureRequestFaults _faults;

    public FaultySignatureOwner(SignatureRequestFaults faults)
    {
        _faults = faults;
    }

    public string OwnerKind => PaymentAuthorizationsConstants.RecordKind;

    public Task<bool> CanManageAsync(ClaimsPrincipal user, RecordRef owner, CancellationToken cancellationToken = default)
        => Task.FromResult(true);

    public Task LinkShownAsync(SignatureRequest request, string userId, CancellationToken cancellationToken = default)
        => request.ItemId == _faults.LinkShownFailsFor
            ? throw new InvalidOperationException("The authorization is busy on purpose.")
            : Task.CompletedTask;
}

/// <summary>
/// The signature request service, failing where a test says so.
/// </summary>
public sealed class FaultySignatureRequests : ISignatureRequestService
{
    private readonly DefaultSignatureRequestService _requests;
    private readonly SignatureRequestFaults _faults;

    public FaultySignatureRequests(
        IServiceProvider services,
        SignatureRequestFaults faults)
    {
        _requests = ActivatorUtilities.CreateInstance<DefaultSignatureRequestService>(services);
        _faults = faults;
    }

    public Task<SignatureRequestResult> CreateAsync(SignatureRequestCreate request, CancellationToken cancellationToken = default)
        => _requests.CreateAsync(request, cancellationToken);

    public Task<SignatureRequest> FindAsync(string requestId, CancellationToken cancellationToken = default)
        => requestId is not null && requestId == _faults.FindFailsFor
            ? throw new IOException("The request can't be read on purpose.")
            : _requests.FindAsync(requestId, cancellationToken);

    public Task<SignatureLink> OpenAsync(string token, SignatureSubmission visitor = null, CancellationToken cancellationToken = default)
        => _requests.OpenAsync(token, visitor, cancellationToken);

    public Task<SignatureRequestResult> SignAsync(string token, SignatureSubmission submission, CancellationToken cancellationToken = default)
        => _requests.SignAsync(token, submission, cancellationToken);

    public Task<SignatureRequestResult> DeclineAsync(string token, string reason, SignatureSubmission submission = null, CancellationToken cancellationToken = default)
        => _requests.DeclineAsync(token, reason, submission, cancellationToken);

    public Task<SignatureRequestResult> RevokeAsync(string requestId, string userId, string reason, CancellationToken cancellationToken = default)
        => requestId is not null && requestId == _faults.RevokeFailsFor
            ? throw new IOException("The request can't be revoked on purpose.")
            : _requests.RevokeAsync(requestId, userId, reason, cancellationToken);

    public Task<SignatureRequestResult> RenewLinkAsync(string requestId, bool sendEmail, CancellationToken cancellationToken = default)
        => _requests.RenewLinkAsync(requestId, sendEmail, cancellationToken);

    public Task<IReadOnlyList<SignatureRequest>> ListForOwnerAsync(RecordRef owner, CancellationToken cancellationToken = default)
        => _requests.ListForOwnerAsync(owner, cancellationToken);

    public Task<bool> DeleteAsync(string requestId, CancellationToken cancellationToken = default)
        => _requests.DeleteAsync(requestId, cancellationToken);
}
