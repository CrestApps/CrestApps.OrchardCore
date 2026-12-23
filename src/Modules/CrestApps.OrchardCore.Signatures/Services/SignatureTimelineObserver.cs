using System.Globalization;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Signatures.Services;

/// <summary>
/// Writes the history of a signature request on the timeline of the record signed: requested, signed, declined and
/// revoked, each at the time it happened and once, however often or late this is told. The entries are internal; the
/// signing link is never written.
/// </summary>
internal sealed class SignatureTimelineObserver : ISignatureObserver
{
    private readonly ITimelineService _timeline;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public SignatureTimelineObserver(
        ITimelineService timeline,
        IClock clock,
        IStringLocalizer<SignatureTimelineObserver> stringLocalizer)
    {
        _timeline = timeline;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task RequestedAsync(SignatureRequest request, string signUrl, CancellationToken cancellationToken = default)
        => AddAsync(request, string.IsNullOrEmpty(request.Signer.Email)
            ? S["Signature of '{0}' requested from {1}.", request.DocumentTitle, request.Signer.Name]
            : S["Signature of '{0}' requested from {1} ({2}).", request.DocumentTitle, request.Signer.Name, request.Signer.Email], request.RequestedByName, "requested", request.LinkCreatedUtc ?? request.CreatedUtc, cancellationToken);

    /// <inheritdoc/>
    public Task SignedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
        => AddAsync(request, string.IsNullOrEmpty(request.CertificateAttachmentId)
            ? S["'{0}' signed by {1}.", request.DocumentTitle, request.Evidence?.SignerName ?? request.Signer.Name]
            : S["'{0}' signed by {1}. The signed copy is kept with its signature request.", request.DocumentTitle, request.Evidence?.SignerName ?? request.Signer.Name], request.Evidence?.SignerName, "signed", request.Evidence?.SignedUtc ?? request.ClosedUtc, cancellationToken);

    /// <inheritdoc/>
    public Task DeclinedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
        => AddAsync(request, string.IsNullOrEmpty(request.DeclineReason)
            ? S["{0} declined to sign '{1}'.", request.Signer.Name, request.DocumentTitle]
            : S["{0} declined to sign '{1}': {2}", request.Signer.Name, request.DocumentTitle, request.DeclineReason], request.Signer.Name, "declined", request.ClosedUtc, cancellationToken);

    /// <inheritdoc/>
    public Task RevokedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
        => AddAsync(request, S["The signature request for '{0}' to {1} was revoked.", request.DocumentTitle, request.Signer.Name], null, "revoked", request.ClosedUtc, cancellationToken);

    private async Task AddAsync(SignatureRequest request, string body, string authorName, string happened, DateTime? happenedUtc, CancellationToken cancellationToken)
    {
        if (request.Owner.IsEmpty)
        {
            return;
        }

        var time = DateTime.SpecifyKind(happenedUtc ?? _clock.UtcNow, DateTimeKind.Utc);

        // A request is answered once, but asked again with every new link, so the time tells those apart.
        var externalId = $"signature-request:{request.ItemId}:{happened}";

        if (happened == "requested")
        {
            externalId += string.Create(CultureInfo.InvariantCulture, $":{time:yyyyMMddHHmmssfff}");
        }

        if (await _timeline.FindByExternalIdAsync(externalId, cancellationToken) is not null)
        {
            return;
        }

        await _timeline.AddAsync(new TimelineEntry
        {
            Subject = request.Owner,
            Kind = TimelineConstants.Kinds.Event,
            Visibility = TimelineVisibility.Internal,
            AuthorName = authorName,
            Body = body,
            ExternalId = externalId,
            CreatedUtc = time,
        }, cancellationToken);
    }
}
