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
            MoodleTables.Groups => S["Course groups"],
            MoodleTables.GroupMembers => S["Members of course groups"],
            MoodleTables.Courses => S["Courses"],
            MoodleTables.CourseModules => S["Activities"],
            MoodleLedgerKinds.CourseNotes => S["Notes on courses"],
            MoodleLedgerKinds.PublishedCourses => S["Courses put online"],
            MoodleLedgerKinds.CategoryStaff => S["Course staff through a category"],
            MoodleLedgerKinds.StaffSiteRoles => S["Site roles of course staff"],
            MoodleTables.Enrolments => S["Enrollments"],
            MoodleTables.CourseModuleCompletions => S["Completed activities"],
            MoodleTables.CourseCompletions => S["Completed courses"],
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
            MoodleReasons.Unanswered => S["A question about it has no answer yet. Answer it, then do the dry run again."],
            MoodleReasons.SystemAccount => S["It is the account of visitors, which belongs to nobody."],
            MoodleReasons.DeletedInMoodle => S["It was deleted in Moodle."],
            MoodleReasons.NoEmail => S["The person has no valid email in Moodle, and a user here needs one."],
            MoodleReasons.SharedEmail => S["Another account has the same email, and that one was chosen."],
            MoodleReasons.SamePerson => S["Another account with the same email is the same person, so the records of both go to one user."],
            MoodleReasons.SamePersonNotBrought => S["Another account with the same email is the same person, and that one could not be brought."],
            MoodleReasons.ExistsHere => S["The person has a user here, and people who do are left out, as you chose."],
            MoodleReasons.ExistsHereUnconfirmed => S["A user here has the same email but never confirmed it, so it may be somebody else. Confirm the email of that user, or choose that such users are matched too."],
            MoodleReasons.SeveralHere => S["Several users here have the same email. Give all but one another email."],
            MoodleReasons.EmailTakenHere => S["The email was changed in Moodle to one that another user here has. The user was left as it was."],
            MoodleReasons.UserRefused => S["The site refused the user: {0}.", Value(reason, 0)],
            MoodleReasons.PersonNotBrought => S["The person it is about was not brought."],
            MoodleReasons.ParentNotBrought => S["What it belongs to was not brought."],
            MoodleReasons.ChosenNot => S["It was left out, as you chose."],
            MoodleReasons.FeatureOff => S["The feature '{0}' is off. Enable it, then do the run again.", Value(reason, 0)],
            MoodleReasons.Refused => S["The site refused it: {0}", Value(reason, 0)],
            MoodleReasons.CourseNotFinished => S["The import of the course was stopped before its end. Do the run again."],
            MoodleReasons.HiddenInMoodle => S["It is hidden in Moodle, so it is a draft here. Publish it when it should be seen."],
            MoodleReasons.PartsMissing => S["{0} parts of it did not come along, so it is a draft here. Look at them, then publish it.", Value(reason, 0)],
            MoodleReasons.PartOfCourse => S["It is no item of its own here. What it holds is in the course."],
            MoodleReasons.LearnerRole => S["It is the role of learners. Their enrollment in the course gives it."],
            MoodleReasons.RoleLevel => S["It is a role on one activity, block or person in Moodle. Roles here are for the site or for a course."],
            MoodleReasons.RoleMissing => S["The role '{0}' is not on this site any more, or is not one that can be given.", Value(reason, 0)],
            MoodleReasons.RoleNotAllowed => S["The person who started the run may not give the role '{0}'.", Value(reason, 0)],
            MoodleReasons.NoCourses => S["The category has no course that is moved."],
            MoodleReasons.EnrolledHere => S["The person already has an enrollment of this site in the course, which stays as it is."],
            MoodleReasons.TeachesCourse => S["The person teaches the course in Moodle, so they are not among its learners here."],
            MoodleReasons.StartsLater => S["The enrolment begins on {0}. It is suspended until then, so resume it on that day.", Value(reason, 0)],
            MoodleReasons.ActivityNotBrought => S["The activity it is about did not come along."],
            MoodleReasons.NotImported or MoodleReasons.NeedsAttention => new LocalizedString(reason.Code, Value(reason, 0) ?? string.Empty),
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
