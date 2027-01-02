using CrestApps.OrchardCore.ProfessionalServices.Portal.Services;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal.Controllers;

/// <summary>
/// The portal page.
/// </summary>
public class ProfessionalServicesPortalViewModel
{
    public ProfessionalServicesPortalViewer Viewer { get; set; }

    public IReadOnlyList<ProfessionalServicesPortalTile> Tiles { get; set; } = [];

    public int WaitingApprovals { get; set; }
}
