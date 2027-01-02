namespace CrestApps.OrchardCore.Learning.Moodle;

/// <summary>
/// The constants of Learning Moodle.
/// </summary>
public static class MoodleConstants
{
    /// <summary>
    /// The module, which is also the area of its pages.
    /// </summary>
    public const string ModuleId = "CrestApps.OrchardCore.Learning.Moodle";

    /// <summary>
    /// The import of Moodle course backups. Its id is from when the import lived in Learning Assessments, so a site
    /// that has it on keeps it on.
    /// </summary>
    public const string ImportFeature = "CrestApps.OrchardCore.Learning.Assessments.MoodleImport";

    /// <summary>
    /// The move of a whole Moodle site, with its people and their records.
    /// </summary>
    public const string MoveFeature = "CrestApps.OrchardCore.Learning.Moodle.Move";

    /// <summary>
    /// What is kept of Moodle courses to be read, which stays when the move is turned off.
    /// </summary>
    public const string ArchiveFeature = "CrestApps.OrchardCore.Learning.Moodle.Archive";

    /// <summary>
    /// The collection the archive is kept in.
    /// </summary>
    public const string ArchiveCollectionName = "MoodleArchive";

    /// <summary>
    /// The collection the moves are kept in.
    /// </summary>
    public const string MoveCollectionName = "MoodleMove";

    /// <summary>
    /// The configuration section of the move.
    /// </summary>
    public const string MoveConfigurationSection = "CrestApps:Learning:MoodleMove";

    /// <summary>
    /// The importer of the runs, as the import ledger keeps it.
    /// </summary>
    public const string Importer = "Moodle";

    /// <summary>
    /// The importer of the comparisons with Moodle, which are apart from the runs in the import ledger.
    /// </summary>
    public const string ComparisonImporter = "MoodleComparison";
}
