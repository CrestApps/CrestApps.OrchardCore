using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;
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
            MoodleTables.GradeItems => S["Graded items"],
            MoodleTables.Grades => S["Grades"],
            MoodleTables.GradeLetters => S["Grade letters"],
            MoodleLedgerKinds.Gradebooks => S["Course grading"],
            MoodleLedgerKinds.GradingNotes => S["Notes on course grading"],
            MoodleTables.Groupings => S["Groupings of course groups"],
            MoodleTables.QuizAttempts => S["Quiz attempts"],
            MoodleTables.QuizGrades => S["Quiz scores"],
            MoodleLedgerKinds.PackageHistory => S["Package attempts"],
            MoodleTables.Submissions => S["Submitted work"],
            MoodleTables.SubmissionGrades => S["Feedback on submitted work"],
            MoodleLedgerKinds.TeamWork => S["Team work of each member"],
            MoodleLedgerKinds.ExtensionNotes => S["Later due dates"],
            MoodleTables.FeedbackCompletions => S["Answered surveys"],
            MoodleTables.ChoiceAnswers => S["Answered polls"],
            MoodleTables.Certificates => S["Kinds of certificates"],
            MoodleTables.CertificateIssues => S["Certificates of people"],
            MoodleTables.Badges => S["Kinds of badges"],
            MoodleTables.BadgeIssues => S["Badges of people"],
            MoodleLedgerKinds.BadgeCredentials => S["Digital credentials of badges"],
            MoodleTables.Competencies => S["Competencies"],
            MoodleTables.UserCompetencies => S["Competencies of people"],
            MoodleTables.PlanTemplates => S["Learning plan templates"],
            MoodleTables.PlanTemplateCohorts => S["Learning plans of cohorts"],
            MoodleTables.Plans => S["Learning plans of people"],
            MoodleTables.CourseCompetencies => S["Competencies of courses"],
            MoodleTables.CourseUserCompetencies => S["Competencies of people in one course"],
            MoodleTables.ForumDiscussions => S["Forum topics"],
            MoodleTables.ForumPosts => S["Forum posts"],
            MoodleTables.GlossaryEntries => S["Glossary entries"],
            MoodleTables.WikiPages => S["Wiki pages"],
            MoodleTables.DatabaseRecords => S["Database entries"],
            MoodleTables.Comments => S["Comments on entries and pages"],
            MoodleLedgerKinds.ArchivedActivities => S["Texts and files of activities that are not imported"],
            MoodleLedgerKinds.DeletedRecords => S["Deleted in Moodle since an earlier run"],
            MoodleTables.Files => S["Files"],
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
            MoodleReasons.UnpublishedHere => S["It was taken offline here after an earlier run put it online, so it stays offline."],
            MoodleReasons.GoneInMoodle => S["It was deleted in Moodle after an earlier run brought it. It is still here. It was under '{0}'.", DescribeKind(Value(reason, 0))?.Value ?? Value(reason, 0)],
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
            MoodleReasons.PublishRefused => S["This site refused to publish it, so it is a draft here. The plan of the site may have no room for another published course."],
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
            MoodleReasons.PartOfActivity => S["It is the score of an activity, which has it here."],
            MoodleReasons.NotGraded => S["Nothing was graded."],
            MoodleReasons.CategoryTotal => S["It is the total of a group of grades. The gradebook here works it out from the scores."],
            MoodleReasons.CategoryOverridden => S["It is the total of a group of grades that a teacher set by hand. The gradebook here works totals out from the scores."],
            MoodleReasons.GradeItemNotBrought => S["The item it is a score for has no activity and was left out. The final grade still has it."],
            MoodleReasons.SecondGrade => S["It is a second grade for the same activity, or one for an outcome. An activity here has one score."],
            MoodleReasons.ScoreOverridden => S["A teacher set it by hand in Moodle. It came over as they set it."],
            MoodleReasons.ScoreExcluded => S["Moodle leaves it out of the totals for this person. Here it counts when the course grade is worked out again."],
            MoodleReasons.GradedHere => S["Somebody already set weights or grade categories for the course here. They were kept."],
            MoodleReasons.GradesDiffer => S["{0} people would get another course grade from the same scores here, by up to {1} percentage points. Their grades from Moodle stay until somebody in the course gets a new result.", Value(reason, 0), Value(reason, 1)],
            MoodleReasons.GradeMedian => S["Moodle takes the median of {0}. Here it is the mean.", GradeGroup(reason)],
            MoodleReasons.GradeLowest => S["Moodle takes the lowest grade of {0}. Here it is the mean.", GradeGroup(reason)],
            MoodleReasons.GradeHighest => S["Moodle takes the highest grade of {0}. Here it is the mean.", GradeGroup(reason)],
            MoodleReasons.GradeMode => S["Moodle takes the most frequent grade of {0}. Here it is the mean.", GradeGroup(reason)],
            MoodleReasons.GradeDropped => S["Moodle leaves the lowest grades of {0} out. Here that works only for one group of grades with no group inside, so they all count.", GradeGroup(reason)],
            MoodleReasons.GradeExtraCredit => S["'{0}' is extra credit in Moodle. Here it has the weight 0, so it adds nothing.", Value(reason, 0)],
            MoodleReasons.GradeFormula => S["A formula works out the grade of '{0}' in Moodle. Here it is worked out from the scores.", Value(reason, 0)],
            MoodleReasons.GradeItemMissing => S["'{0}' counts in Moodle and did not come along, so it does not count here.", Value(reason, 0)],
            MoodleReasons.GradeMissing => S["{0} people have no score yet for something that counts. Moodle leaves it out until it is graded. Here it counts as 0.", Value(reason, 0)],
            MoodleReasons.GradeOverridden => S["{0} people have a course grade that a teacher set by hand.", Value(reason, 0)],
            MoodleReasons.Preview => S["A teacher looked at the quiz with it. It is no attempt of a learner."],
            MoodleReasons.NotBegun => S["Moodle made the attempt ready, and the person never began it."],
            MoodleReasons.NoQuestions => S["None of its questions came along, so there is nothing here the answers can belong to. The score of the person is with the grades."],
            MoodleReasons.AnswersAsText => S["The answers are kept as text that can be read. They don't count in the analysis of the questions, because a question was changed since, or is scored in another way here."],
            MoodleReasons.NotFinished => S["The person had not finished it. What they did is kept, and they begin anew here."],
            MoodleReasons.Anonymous => S["It is one of the anonymous answers to this survey. Nothing here says which one it is, or whose."],
            MoodleReasons.StartedHere => S["The person already began it here, so what they did here stays."],
            MoodleReasons.BeginsAnew => S["The person had not finished it. Moodle has nothing to go on from, or the package was changed since, so they begin at the start. Their attempts are kept."],
            MoodleReasons.NothingHandedIn => S["Nothing was handed in."],
            MoodleReasons.DraftNotHandedIn => S["The person wrote a draft and never handed it in, so no grader saw it. It stays in Moodle."],
            MoodleReasons.PartOfSubmission => S["It came over with the work it is for."],
            MoodleReasons.PartOfTeamWork => S["It is the work of a team. Each member has it here as their own."],
            MoodleReasons.NoTeamMembers => S["It is the work of a team nobody is in any more."],
            MoodleReasons.GradeNotReleased => S["The grade of {0} points was not released in Moodle, so the work waits for a grader here.", Value(reason, 0)],
            MoodleReasons.GradedBlind => S["Graders in Moodle didn't see whose work it is. Here they do."],
            MoodleReasons.FilesMissing => S["{0} files of it are not in the backup.", Value(reason, 0)],
            MoodleReasons.ExtensionNotBrought => S["The person had until {0} to hand in. The due date here is the same for everyone.", Value(reason, 0)],
            MoodleReasons.CertificationMissing => S["The certification you chose for it is not there any more. Choose another."],
            MoodleReasons.CompetencyNested => S["It is part of '{0}' in Moodle. Skills are in one list here, so it stands on its own.", Value(reason, 0)],
            MoodleReasons.CompetencyUnnamed => S["A course backup names the competency by its number alone ({0}). Move a package of the whole site to bring it, or choose the skill on the course yourself.", Value(reason, 0) ?? "-"],
            MoodleReasons.CompetencyNotEarned => S["In Moodle, completing the course doesn't give the competency by itself, so it gives no skill here."],
            MoodleReasons.NotProficient => S["The person is not proficient in Moodle, so they get no skill."],
            MoodleReasons.RatedInCourse => S["The rating counts in this course alone. The one for the whole site gives the skill."],
            MoodleReasons.PlanWithoutCourses => S["No competency of the learning plan has a course in Moodle, and a path here is made of courses. Make one by hand if people still need it."],
            MoodleReasons.PlanCompetenciesLeft => S["{0} competencies of the learning plan have no course that came along, so the path doesn't ask for them.", Value(reason, 0)],
            MoodleReasons.PlanOfCohort => S["Moodle gives the learning plan to the cohort '{0}'. Make a required learning with the path for that cohort, because that tells its members.", Value(reason, 0)],
            MoodleReasons.PlanOfOnePerson => S["The learning plan was made for this person alone. A path here is for everyone, so it stays in Moodle."],
            MoodleReasons.PlanNotStarted => S["The learning plan is a draft or waits for a review in Moodle, so the person has not started it."],
            MoodleReasons.PathStartedHere => S["The person already started the path here. Their progress here stays."],
            MoodleReasons.InArchive => S["It is kept in the Moodle archive, where the people who teach the course can read it."],
            MoodleReasons.InArchiveWithoutFiles => S["It is kept in the Moodle archive without {0} of its files, which are not in the backup or were refused here.", Value(reason, 0)],
            MoodleReasons.KindNotMoved => DescribeUnmoved(Value(reason, 0)),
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
            MoodleSourceErrors.AlreadyAdded => S["It was added before, as '{0}'.", detail],
            MoodleSourceErrors.Anonymized => S["The backup of '{0}' was made with 'Anonymize user information' on, so its records belong to nobody. Make it again with that setting off.", detail],
            MoodleSourceErrors.TooManyFiles => S["A move has up to {0} of them.", detail],
            MoodleSourceErrors.InUse => S["A run is reading these backups. Wait until it has ended, or cancel it."],
            MoodleSourceErrors.NotFound => S["The backups were deleted."],
            MoodleSourceErrors.HasBackups => S["This move has course backups. Begin another one for the package of a whole site."],
            MoodleSourceErrors.HasPackages => S["This move has the package of a whole site. Begin another one for course backups."],
            MoodleSourceErrors.PackageNeeded => S["A later package has only the files that are new since this one, so this one is still needed. Remove the later one first."],
            MoodleSourceErrors.Preparing => S["The package is being read. That takes a few minutes for a large site. Try again in a while."],
            MoodleSourceErrors.NoRoom => S["The server has no room for the content of the package, which needs {0}. Free some, or ask the person who runs the server.", detail],
            MoodleSourceErrors.PreparationFailed => S["The package could not be read. Try again. If it happens again, the log of the server says why."],
            SitePackageErrors.NotAManifest => S["The file is not the manifest of a package. The exporter gives it the ending .moodle.json."],
            SitePackageErrors.NewerVersion => S["The package was made by a newer exporter than this site knows. Update the site, or use the exporter that came with it."],
            SitePackageErrors.VolumeMissing => S["The file '{0}' of the package is missing.", detail],
            SitePackageErrors.VolumeUnknown => S["The file '{0}' does not belong to this package.", detail],
            SitePackageErrors.VolumeMisplaced => S["The file is '{0}' of the package under another name. Give it its own name back.", detail],
            SitePackageErrors.VolumeTruncated => S["The file '{0}' is not whole. Copy it again from the Moodle server.", detail],
            SitePackageErrors.VolumeTooLarge => S["The file '{0}' is larger than the exporter wrote it. Copy it again from the Moodle server.", detail],
            SitePackageErrors.VolumeAltered => S["The file '{0}' was changed since the exporter wrote it. Copy it again from the Moodle server.", detail],
            SitePackageErrors.PassphraseMissing => S["The package is encrypted. Enter its passphrase first."],
            SitePackageErrors.PassphraseWrong => S["That is not the passphrase of the package."],
            SitePackageErrors.PartMissing => S["The package says it has '{0}', and that is missing. Make the package again.", detail],
            SitePackageErrors.EarlierPackageMissing => S["This package has only the files that are new since the package {0}. Add that one first.", detail],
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
            MoodleRunErrors.EmptySource => S["Add a course backup or a whole package first."],
            MoodleRunErrors.UnreadableSource => DescribeBackupError(result.ErrorDetail, null),
            MoodleRunErrors.Unanswered => S["{0} questions have no answer yet. Answer them, then start the run.", result.ErrorDetail],
            MoodleRunErrors.NothingMoved => S["Nothing came over from these backups yet, so there is nothing to compare. Do a run first."],
            MoodleRunErrors.SourceChanged => S["The last run read other backups than these are now. Do a run first, then compare."],
            MoodleRunErrors.NotFound => S["The run does not exist any more."],
            _ => S["That can't be done with the run as it stands now."],
        };
    }

    // The name of a group of grades, or the course itself.
    private LocalizedString GradeGroup(ImportReason reason)
        => Value(reason, 0) is { Length: > 0 } name ? S["the group '{0}'", name] : S["the course"];

    private LocalizedString DescribeUnmoved(string kind)
        => kind switch
        {
            MoodleTables.Groupings => S["A cohort here stands alone, so there are no groups of groups."],
            _ => S["Records of this kind stay in Moodle."],
        };

    private static string Value(ImportReason reason, int index)
        => reason.Values?.ElementAtOrDefault(index);
}
