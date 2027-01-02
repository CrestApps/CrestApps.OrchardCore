namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The page that begins a move.
/// </summary>
public class MoodleNewMoveViewModel
{
    /// <summary>
    /// Gets or sets the form for the package of a whole site.
    /// </summary>
    public MoodlePackageUploadViewModel Package { get; set; }

    /// <summary>
    /// Gets or sets the packages that are on the server already.
    /// </summary>
    public MoodleServerPackagesViewModel ServerPackages { get; set; }

    /// <summary>
    /// Gets or sets the form for course backups.
    /// </summary>
    public MoodleUploadViewModel Courses { get; set; }
}
