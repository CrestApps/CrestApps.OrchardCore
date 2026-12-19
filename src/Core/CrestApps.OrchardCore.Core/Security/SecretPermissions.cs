using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// The permissions of the Orchard Core Secrets module that this solution checks. Permissions are matched by name, and a
/// library can't reference the module that declares them.
/// </summary>
public static class SecretPermissions
{
    private static readonly Permission _manageSecrets = new("ManageSecrets");

    /// <summary>
    /// Allows seeing the names of the site's secrets. Pointing a credential at a secret takes it: whoever controls the
    /// address a credential is sent to could otherwise read any secret of the site.
    /// </summary>
    public static readonly Permission ViewSecrets = new("ViewSecrets", LocalizationSource.Create("View secrets", typeof(SecretPermissions)), [_manageSecrets]);
}
