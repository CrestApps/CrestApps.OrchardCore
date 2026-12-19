using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Records;

/// <summary>
/// The names record links are stored and exported under.
/// </summary>
public static class RecordLinkConstants
{
    /// <summary>
    /// The YesSql collection of record links.
    /// </summary>
    public const string CollectionName = "RecordLinks";

    /// <summary>
    /// The recipe and deployment step of record links.
    /// </summary>
    public const string RecipeStepName = "RecordLinks";

    /// <summary>
    /// The longest record kind or link kind kept in the index.
    /// </summary>
    public const int KindLength = 64;

    /// <summary>
    /// The longest record id kept in the index.
    /// </summary>
    public const int IdLength = 150;
}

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
