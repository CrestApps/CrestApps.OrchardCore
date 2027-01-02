using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Records;

/// <summary>
/// The permissions of record links. Linking two records is decided by the records' own view permissions; these cover
/// reading and moving every link at once.
/// </summary>
public static class RecordLinkPermissions
{
    /// <summary>
    /// Export, import and report on every record link of the site, whatever the records.
    /// </summary>
    public static readonly Permission ManageRecordLinks = new("ManageRecordLinks", LocalizationSource.Create("Manage every record link", typeof(RecordLinkPermissions)), isSecurityCritical: true);
}
