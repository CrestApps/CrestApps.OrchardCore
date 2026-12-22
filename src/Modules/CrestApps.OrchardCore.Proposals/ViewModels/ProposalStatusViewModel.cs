using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Proposals.Models;

namespace CrestApps.OrchardCore.Proposals.ViewModels;

/// <summary>
/// Where a sent proposal stands, on the page of its estimate.
/// </summary>
public class ProposalStatusViewModel
{
    /// <summary>
    /// The estimate.
    /// </summary>
    public Estimate Estimate { get; set; }

    /// <summary>
    /// The frozen offer.
    /// </summary>
    public ProposalOffer Offer { get; set; }

    /// <summary>
    /// The conversion, once the client signed.
    /// </summary>
    public ProposalConversion Conversion { get; set; }

    /// <summary>
    /// Whether the client signed the proposal, also when its conversion hasn't begun.
    /// </summary>
    public bool IsSigned { get; set; }

    /// <summary>
    /// The master agreement the client is asked to sign.
    /// </summary>
    public string WaiverName { get; set; }

    /// <summary>
    /// The agreement it became, when the user may see it.
    /// </summary>
    public string AgreementName { get; set; }

    /// <summary>
    /// The number of the first invoice.
    /// </summary>
    public string InvoiceNumber { get; set; }

    /// <summary>
    /// Whether the user may try the conversion again.
    /// </summary>
    public bool CanConvert { get; set; }

    /// <summary>
    /// Whether the user may close the signed proposal without an agreement.
    /// </summary>
    public bool CanClose { get; set; }
}
