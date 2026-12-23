using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Proposals.Services;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Proposals.Workflows;

/// <summary>
/// Starts workflows when a signed proposal was converted.
/// </summary>
internal sealed class ProposalWorkflowObserver : IProposalObserver
{
    private readonly IWorkflowManager _workflows;

    public ProposalWorkflowObserver(IWorkflowManager workflows)
    {
        _workflows = workflows;
    }

    // Runs in a unit of work of its own, and again when it fails, so nothing has to be deferred.
    public Task ConvertedAsync(Estimate estimate, ProposalConversion conversion, CancellationToken cancellationToken = default)
        => _workflows.TriggerEventAsync(nameof(ProposalConvertedEvent), new Dictionary<string, object>
        {
            ["EstimateId"] = estimate.ItemId,
            ["Number"] = estimate.Number,
            ["Client"] = estimate.BillTo?.Party.ToString(),
            ["SignerName"] = estimate.AcceptanceEvidence?.SignerName,
            ["SignerEmail"] = estimate.AcceptanceEvidence?.SignerEmail,
            ["SignedUtc"] = estimate.AcceptanceEvidence?.SignedUtc,
            ["AgreementId"] = conversion.AgreementId,
            ["InvoiceId"] = conversion.InvoiceId,
            ["RenewsAgreementId"] = estimate.GetProposalOffer()?.RenewsAgreementId,
        }, estimate.ItemId);
}
