using CrestApps.OrchardCore.BusinessDocuments.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Prints the terms of the agreement on the document of a sent proposal, in the words the client signs.
/// </summary>
internal sealed class ProposalDocumentContributor : IInvoiceDocumentContributor
{
    internal readonly IStringLocalizer S;

    public ProposalDocumentContributor(IStringLocalizer<ProposalDocumentContributor> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public Task ContributeAsync(InvoicingDocument source, BusinessDocument document, CancellationToken cancellationToken = default)
    {
        if (source is Estimate estimate && estimate.GetProposalOffer()?.Summary is { Count: > 0 } summary)
        {
            document.Sections.Insert(0, new BusinessDocumentSection
            {
                Title = S["What you agree to"],
                Text = string.Join('\n', summary),
            });
        }

        return Task.CompletedTask;
    }
}
