using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Proposals.Indexes;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Waivers;
using YesSql;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Converts a proposal when it, or the master agreement it waits for, is signed anywhere. Signatures keeps what an observer
/// has to do and does it again after a crash, so a signature is never lost between here and the agreement.
/// </summary>
internal sealed class ProposalSignatureObserver : ISignatureObserver
{
    private readonly IProposalConversionService _conversions;
    private readonly IEstimateCommandService _estimates;
    private readonly ISession _session;

    public ProposalSignatureObserver(
        IProposalConversionService conversions,
        IEstimateCommandService estimates,
        ISession session)
    {
        _conversions = conversions;
        _estimates = estimates;
        _session = session;
    }

    public async Task SignedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
    {
        if (await FindProposalAsync(request, cancellationToken) is not { } estimateId)
        {
            return;
        }

        var result = await _conversions.ConvertAsync(estimateId, cancellationToken);

        // Not even begun, because someone else changed the proposal at that moment: Signatures tells this again.
        if (result.Conversion is null && result.Error is not null)
        {
            throw new InvalidOperationException($"The signed proposal '{estimateId}' could not be converted yet: {result.Error}");
        }
    }

    public async Task DeclinedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Owner.Kind == InvoicingConstants.EstimateReferenceType)
        {
            await _estimates.DeclineAsync(request.Owner.Id, request.DeclineReason, cancellationToken);
        }
    }

    private async Task<string> FindProposalAsync(SignatureRequest request, CancellationToken cancellationToken)
    {
        if (request.Owner.Kind == InvoicingConstants.EstimateReferenceType)
        {
            return request.Owner.Id;
        }

        if (request.Owner.Kind != WaiversConstants.DocumentRecordKind)
        {
            return null;
        }

        var requestId = request.ItemId;

        return (await _session.QueryIndex<ProposalIndex>(index => index.WaiverRequestId == requestId, collection: InvoicingConstants.CollectionName).FirstOrDefaultAsync(cancellationToken))?.ItemId;
    }
}
