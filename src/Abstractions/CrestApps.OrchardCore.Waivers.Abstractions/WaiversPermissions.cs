using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Waivers;

/// <summary>
/// The permissions of the Waivers module.
/// </summary>
public static class WaiversPermissions
{
    /// <summary>
    /// Create, change and retire waiver and consent documents, and publish their versions.
    /// </summary>
    public static readonly Permission ManageWaivers = new("ManageWaivers", LocalizationSource.Create("Manage waiver and consent documents", typeof(WaiversPermissions)));

    /// <summary>
    /// Withdraw signatures, such as a consent a person takes back.
    /// </summary>
    public static readonly Permission ManageWaiverSignatures = new("ManageWaiverSignatures", LocalizationSource.Create("Withdraw signed waivers and consents", typeof(WaiversPermissions)), [ManageWaivers]);

    /// <summary>
    /// See who signed which document, for whom and when.
    /// </summary>
    public static readonly Permission ViewWaiverSignatures = new("ViewWaiverSignatures", LocalizationSource.Create("View signed waivers and consents", typeof(WaiversPermissions)), [ManageWaiverSignatures, ManageWaivers]);

    /// <summary>
    /// Sign waivers and consents, for oneself or for someone in one's care.
    /// </summary>
    public static readonly Permission SignWaivers = new("SignWaivers", LocalizationSource.Create("Sign waivers and consents for yourself or someone in your care", typeof(WaiversPermissions)));
}
