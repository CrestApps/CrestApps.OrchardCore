using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Signatures;

/// <summary>
/// The permissions of the Signatures feature.
/// </summary>
public static class SignaturesPermissions
{
    /// <summary>
    /// Allows revoking signature requests, sending their link again and changing the signature settings.
    /// </summary>
    public static readonly Permission ManageSignatureRequests = new("ManageSignatureRequests", LocalizationSource.Create("Manage signature requests", typeof(SignaturesPermissions)));

    /// <summary>
    /// Allows reading signature requests and their evidence, and downloading their certificates.
    /// </summary>
    public static readonly Permission ViewSignatureRequests = new("ViewSignatureRequests", LocalizationSource.Create("View signature requests and their evidence", typeof(SignaturesPermissions)), [ManageSignatureRequests]);
}
