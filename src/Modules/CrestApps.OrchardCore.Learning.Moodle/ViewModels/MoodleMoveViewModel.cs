using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// One move: its backups, its answers and its runs.
/// </summary>
public class MoodleMoveViewModel
{
    /// <summary>
    /// Gets or sets the source.
    /// </summary>
    public MoodleSource Source { get; set; }

    /// <summary>
    /// Gets or sets the upload form.
    /// </summary>
    public MoodleUploadViewModel Upload { get; set; }

    /// <summary>
    /// Gets or sets the newest saved answers, or <see langword="null"/>.
    /// </summary>
    public MoodleMapping Mapping { get; set; }

    /// <summary>
    /// Gets or sets the run that has not ended, or <see langword="null"/>.
    /// </summary>
    public MoodleRunRow OpenRun { get; set; }

    /// <summary>
    /// Gets or sets whether the open run reads this source, which then can't change.
    /// </summary>
    public bool IsInUse { get; set; }

    /// <summary>
    /// Gets or sets the backups.
    /// </summary>
    public AdminListContext Files { get; set; }

    /// <summary>
    /// Gets or sets the runs.
    /// </summary>
    public AdminListContext Runs { get; set; }

    /// <summary>
    /// Gets or sets the last run, when it is a dry run that needs more than the plan of this site allows.
    /// </summary>
    public string DryRunOverPlan { get; set; }

    /// <summary>
    /// Gets or sets whether a run brought these backups, so there is something to compare.
    /// </summary>
    public bool CanCompare { get; set; }

    /// <summary>
    /// Gets or sets the last comparison, or <see langword="null"/>.
    /// </summary>
    public MoodleComparisonViewModel Comparison { get; set; }

    /// <summary>
    /// Gets or sets the waves of invitations to the people it brought.
    /// </summary>
    public AdminListContext Invitations { get; set; }

    /// <summary>
    /// Gets or sets the packages of the whole site.
    /// </summary>
    public AdminListContext Packages { get; set; }

    /// <summary>
    /// Gets or sets the form for a new package.
    /// </summary>
    public MoodlePackageUploadViewModel PackageUpload { get; set; }

    /// <summary>
    /// Gets or sets whether the package a run would read is ready, or <see langword="null"/> when there is none.
    /// </summary>
    public MoodlePackageStateViewModel PackageState { get; set; }

    /// <summary>
    /// Gets or sets what the package a run would read has.
    /// </summary>
    public MoodlePackageContentsViewModel PackageContents { get; set; }

    /// <summary>
    /// Gets or sets whether the site can keep the passwords a package has.
    /// </summary>
    public bool CanKeepPasswords { get; set; }

    /// <summary>
    /// Gets or sets the packages in the folder of the server that the move doesn't have.
    /// </summary>
    public MoodleServerPackagesViewModel ServerPackages { get; set; }

    /// <summary>
    /// Gets or sets when the uploaded files are deleted, in UTC.
    /// </summary>
    public DateTime? DeletionUtc { get; set; }
}
