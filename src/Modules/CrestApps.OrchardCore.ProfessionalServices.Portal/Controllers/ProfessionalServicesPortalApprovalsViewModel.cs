namespace CrestApps.OrchardCore.ProfessionalServices.Portal.Controllers;

/// <summary>
/// The approvals page.
/// </summary>
public class ProfessionalServicesPortalApprovalsViewModel
{
    public string AccountName { get; set; }

    public IReadOnlyList<ProfessionalServicesPortalApprovalItem> Requests { get; set; } = [];
}
