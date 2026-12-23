using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Proposals.ViewModels;

/// <summary>
/// The proposal settings in the admin.
/// </summary>
public class ProposalSettingsViewModel
{
    /// <summary>
    /// The document every client signs once.
    /// </summary>
    public string MasterAgreementDocumentId { get; set; }

    /// <summary>
    /// Whether renewal proposals are sent by themselves.
    /// </summary>
    public bool SendRenewalProposals { get; set; }

    /// <summary>
    /// The documents to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Documents { get; set; } = [];
}
