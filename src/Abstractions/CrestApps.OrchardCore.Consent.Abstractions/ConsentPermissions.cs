using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Consent;

/// <summary>
/// The permissions of the consent records.
/// </summary>
public static class ConsentPermissions
{
    /// <summary>
    /// Record and withdraw consents.
    /// </summary>
    public static readonly Permission ManageConsentGrants = new("ManageConsentGrants", LocalizationSource.Create("Record and withdraw people's consents", typeof(ConsentPermissions)));

    /// <summary>
    /// See the consents people gave, with their evidence.
    /// </summary>
    public static readonly Permission ViewConsentGrants = new("ViewConsentGrants", LocalizationSource.Create("View people's consents and their evidence", typeof(ConsentPermissions)), [ManageConsentGrants]);
}
