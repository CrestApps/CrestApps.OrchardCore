using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Says what the ledger of a move from Moodle keeps as codes.
/// </summary>
public sealed class MoodleLedgerText : IImportLedgerText
{
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleLedgerText"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleLedgerText(IStringLocalizer<MoodleLedgerText> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Importer
        => MoodleConstants.Importer;

    /// <inheritdoc/>
    public LocalizedString DescribeKind(string sourceKind)
        => sourceKind switch
        {
            MoodleTables.Users => S["People"],
            MoodleTables.RoleAssignments => S["Roles"],
            MoodleTables.CourseCategories => S["Course categories"],
            MoodleTables.Cohorts => S["Cohorts"],
            MoodleTables.CohortMembers => S["Cohort members"],
            MoodleTables.Courses => S["Courses"],
            _ => null,
        };

    /// <inheritdoc/>
    public LocalizedString DescribeReason(ImportReason reason)
    {
        ArgumentNullException.ThrowIfNull(reason);

        return reason.Code switch
        {
            MoodleReasons.Error => S["Something went wrong. The log of the site has the details under {0}.", Value(reason, 0)],
            MoodleReasons.DeletedHere => S["It was deleted here after an earlier run brought it, so it was not brought again."],
            MoodleReasons.ChangedHere => S["It was changed here and in Moodle since an earlier run. The one here was kept."],
            MoodleReasons.TooManyFailures => S["The run stopped itself because {0} of {1} records failed. Look at the failed records, then go on.", Value(reason, 0), Value(reason, 1)],
            MoodleReasons.SourceUnreadable => S["The run stopped because the backups can't be read: {0}", DescribeBackupError(Value(reason, 0), null)],
            _ => null,
        };
    }

    /// <summary>
    /// Says why a backup was refused.
    /// </summary>
    /// <param name="error">One of <see cref="MoodleBackupErrors"/> or <see cref="MoodleSourceErrors"/>.</param>
    /// <param name="detail">What the error is about.</param>
    /// <returns>The sentence.</returns>
    public LocalizedString DescribeBackupError(string error, string detail)
        => error switch
        {
            MoodleBackupErrors.NotAnArchive => S["The file is not a Moodle backup. Moodle gives its course backups the ending .mbz."],
            MoodleBackupErrors.UnsafeArchive => S["The file was refused because of something in it: {0}.", detail],
            MoodleBackupErrors.NoBackupFile => S["The backup, or the file that says what is in it, is missing."],
            MoodleBackupErrors.InvalidXml => S["The file '{0}' in the backup can't be read. Make the backup again in Moodle.", detail],
            MoodleBackupErrors.NotACourse => S["This is the backup of one activity or section. Make the backup of the whole course."],
            MoodleBackupErrors.SeveralSites => S["This backup is from another Moodle site ({0}). One move has the backups of one site.", detail],
            MoodleSourceErrors.AlreadyAdded => S["This backup was added before, as '{0}'.", detail],
            MoodleSourceErrors.Anonymized => S["The backup of '{0}' was made with 'Anonymize user information' on, so its records belong to nobody. Make it again with that setting off.", detail],
            MoodleSourceErrors.TooManyFiles => S["A move has up to {0} backups.", detail],
            MoodleSourceErrors.InUse => S["A run is reading these backups. Wait until it has ended, or cancel it."],
            MoodleSourceErrors.NotFound => S["The backups were deleted."],
            _ => S["The backup can't be read."],
        };

    /// <summary>
    /// Says why a run was not started or changed.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <returns>The sentence.</returns>
    public LocalizedString DescribeRunError(MoodleRunResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return result.Error switch
        {
            MoodleRunErrors.AnotherRun => S["Another run has not ended yet. Wait until it has, or cancel it."],
            MoodleRunErrors.EmptySource => S["Add a course backup first."],
            MoodleRunErrors.UnreadableSource => DescribeBackupError(result.ErrorDetail, null),
            MoodleRunErrors.Unanswered => S["{0} questions have no answer yet. Answer them, then start the run.", result.ErrorDetail],
            MoodleRunErrors.NotFound => S["The run does not exist any more."],
            _ => S["That can't be done with the run as it stands now."],
        };
    }

    private static string Value(ImportReason reason, int index)
        => reason.Values?.ElementAtOrDefault(index);
}
