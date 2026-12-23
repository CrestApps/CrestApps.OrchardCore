using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Proposals;

/// <summary>
/// The permissions of the Proposals module. Writing and sending a proposal needs those of what it makes: managing
/// estimates and agreements, renewing agreements for a renewal, and issuing invoices to charge automatically or to issue
/// the first invoice.
/// </summary>
public static class ProposalsPermissions
{
    /// <summary>
    /// Allows changing the settings of proposals.
    /// </summary>
    public static readonly Permission ManageProposalSettings = new("ManageProposalSettings", LocalizationSource.Create("Manage the proposal settings", typeof(ProposalsPermissions)));
}
