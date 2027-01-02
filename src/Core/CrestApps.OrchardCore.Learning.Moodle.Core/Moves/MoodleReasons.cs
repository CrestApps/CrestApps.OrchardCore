namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// The codes that say why a record has its outcome. <see cref="MoodleLedgerText"/> makes a sentence of each.
/// </summary>
public static class MoodleReasons
{
    /// <summary>
    /// An error nobody foresaw. The value is the id the error is logged under.
    /// </summary>
    public const string Error = "Error";

    /// <summary>
    /// The record was deleted here after an earlier run carried it.
    /// </summary>
    public const string DeletedHere = "DeletedHere";

    /// <summary>
    /// The course was taken offline here after an earlier run put it online.
    /// </summary>
    public const string UnpublishedHere = "UnpublishedHere";

    /// <summary>
    /// The record changed here and in Moodle since an earlier run carried it.
    /// </summary>
    public const string ChangedHere = "ChangedHere";

    /// <summary>
    /// The run stopped because too many records failed. The values are how many failed and how many were looked at.
    /// </summary>
    public const string TooManyFailures = "TooManyFailures";

    /// <summary>
    /// The run stopped because the source was deleted or can't be read. The value is why.
    /// </summary>
    public const string SourceUnreadable = "SourceUnreadable";

    /// <summary>
    /// The question about it has no answer yet, so a dry run can't say what would become of it.
    /// </summary>
    public const string Unanswered = "Unanswered";

    /// <summary>
    /// It is the account Moodle gives its visitors, which is nobody's.
    /// </summary>
    public const string SystemAccount = "SystemAccount";

    /// <summary>
    /// It was deleted in Moodle.
    /// </summary>
    public const string DeletedInMoodle = "DeletedInMoodle";

    /// <summary>
    /// An earlier run brought it, and it is not in the newer package any more. The value is the kind of record.
    /// </summary>
    public const string GoneInMoodle = "GoneInMoodle";

    /// <summary>
    /// The person has no email, or one nobody can have.
    /// </summary>
    public const string NoEmail = "NoEmail";

    /// <summary>
    /// Another account has the same email, and that one was chosen.
    /// </summary>
    public const string SharedEmail = "SharedEmail";

    /// <summary>
    /// It is the same person as another account with the same email, so the records of both go to one user.
    /// </summary>
    public const string SamePerson = "SamePerson";

    /// <summary>
    /// It is the same person as another account with the same email, and that one could not be brought.
    /// </summary>
    public const string SamePersonNotBrought = "SamePersonNotBrought";

    /// <summary>
    /// The person has a user here, and the answer was to leave such people out.
    /// </summary>
    public const string ExistsHere = "ExistsHere";

    /// <summary>
    /// A user here has the same email but never proved that it is theirs.
    /// </summary>
    public const string ExistsHereUnconfirmed = "ExistsHereUnconfirmed";

    /// <summary>
    /// Several users here have the same email.
    /// </summary>
    public const string SeveralHere = "SeveralHere";

    /// <summary>
    /// The email changed in Moodle to one another user here has.
    /// </summary>
    public const string EmailTakenHere = "EmailTakenHere";

    /// <summary>
    /// The site refused the user. The value has the codes of what is wrong.
    /// </summary>
    public const string UserRefused = "UserRefused";

    /// <summary>
    /// The person it is about was not brought.
    /// </summary>
    public const string PersonNotBrought = "PersonNotBrought";

    /// <summary>
    /// What it belongs to, such as its course or cohort, was not brought.
    /// </summary>
    public const string ParentNotBrought = "ParentNotBrought";

    /// <summary>
    /// The answer to the question about it was to leave it out.
    /// </summary>
    public const string ChosenNot = "ChosenNot";

    /// <summary>
    /// The feature that keeps such records is off. The value has its id.
    /// </summary>
    public const string FeatureOff = "FeatureOff";

    /// <summary>
    /// The site refused it. The value says why.
    /// </summary>
    public const string Refused = "Refused";

    /// <summary>
    /// The import of the course was stopped before its end.
    /// </summary>
    public const string CourseNotFinished = "CourseNotFinished";

    /// <summary>
    /// The course importer does not bring it. The value says why.
    /// </summary>
    public const string NotImported = "NotImported";

    /// <summary>
    /// It needs a look after the move. The value says what.
    /// </summary>
    public const string NeedsAttention = "NeedsAttention";

    /// <summary>
    /// It is hidden in Moodle, so it stays a draft.
    /// </summary>
    public const string HiddenInMoodle = "HiddenInMoodle";

    /// <summary>
    /// Parts of it did not come along, so it stays a draft. The value has the number.
    /// </summary>
    public const string PartsMissing = "PartsMissing";

    /// <summary>
    /// The site refused to publish it, so it stays a draft. A plan without room for another published course does that.
    /// </summary>
    public const string PublishRefused = "PublishRefused";

    /// <summary>
    /// The activity is no item of its own here: what it holds is in the course.
    /// </summary>
    public const string PartOfCourse = "PartOfCourse";

    /// <summary>
    /// The person was enrolled in the course here before, and that enrollment stays as it is.
    /// </summary>
    public const string EnrolledHere = "EnrolledHere";

    /// <summary>
    /// The person is in the course to teach it.
    /// </summary>
    public const string TeachesCourse = "TeachesCourse";

    /// <summary>
    /// The activity the record is about did not come along.
    /// </summary>
    public const string ActivityNotBrought = "ActivityNotBrought";

    /// <summary>
    /// The enrolment begins later, so it has no access until somebody gives it.
    /// </summary>
    public const string StartsLater = "StartsLater";

    /// <summary>
    /// The role is the one of learners, which an enrollment gives.
    /// </summary>
    public const string LearnerRole = "LearnerRole";

    /// <summary>
    /// The role is for one activity, block or person, which has no roles here.
    /// </summary>
    public const string RoleLevel = "RoleLevel";

    /// <summary>
    /// The site role is no longer there, or is not one that can be given.
    /// </summary>
    public const string RoleMissing = "RoleMissing";

    /// <summary>
    /// The person who runs the move may not give the site role.
    /// </summary>
    public const string RoleNotAllowed = "RoleNotAllowed";

    /// <summary>
    /// The role is on a category without courses.
    /// </summary>
    public const string NoCourses = "NoCourses";

    /// <summary>
    /// The item is part of an activity, which has the score here.
    /// </summary>
    public const string PartOfActivity = "PartOfActivity";

    /// <summary>
    /// Nothing was graded.
    /// </summary>
    public const string NotGraded = "NotGraded";

    /// <summary>
    /// The total of a category, which is worked out here.
    /// </summary>
    public const string CategoryTotal = "CategoryTotal";

    /// <summary>
    /// The total of a category that a teacher set by hand.
    /// </summary>
    public const string CategoryOverridden = "CategoryOverridden";

    /// <summary>
    /// The item without an activity was left out.
    /// </summary>
    public const string GradeItemNotBrought = "GradeItemNotBrought";

    /// <summary>
    /// The activity has a second grade, and an item here has one.
    /// </summary>
    public const string SecondGrade = "SecondGrade";

    /// <summary>
    /// A teacher set the score by hand.
    /// </summary>
    public const string ScoreOverridden = "ScoreOverridden";

    /// <summary>
    /// The score does not count in Moodle.
    /// </summary>
    public const string ScoreExcluded = "ScoreExcluded";

    /// <summary>
    /// The course was graded in its own way here before the move.
    /// </summary>
    public const string GradedHere = "GradedHere";

    /// <summary>
    /// This site works out other grades from the same scores.
    /// </summary>
    public const string GradesDiffer = "GradesDiffer";

    /// <summary>
    /// The category gives the median.
    /// </summary>
    public const string GradeMedian = "GradeMedian";

    /// <summary>
    /// The category gives the lowest grade.
    /// </summary>
    public const string GradeLowest = "GradeLowest";

    /// <summary>
    /// The category gives the highest grade.
    /// </summary>
    public const string GradeHighest = "GradeHighest";

    /// <summary>
    /// The category gives the most frequent grade.
    /// </summary>
    public const string GradeMode = "GradeMode";

    /// <summary>
    /// Lowest grades are left out where that is not possible here.
    /// </summary>
    public const string GradeDropped = "GradeDropped";

    /// <summary>
    /// An item is extra credit.
    /// </summary>
    public const string GradeExtraCredit = "GradeExtraCredit";

    /// <summary>
    /// A formula gives the grade.
    /// </summary>
    public const string GradeFormula = "GradeFormula";

    /// <summary>
    /// An item that counts was not brought.
    /// </summary>
    public const string GradeItemMissing = "GradeItemMissing";

    /// <summary>
    /// Scores are missing, which counts as 0 here.
    /// </summary>
    public const string GradeMissing = "GradeMissing";

    /// <summary>
    /// The course grade was set by hand.
    /// </summary>
    public const string GradeOverridden = "GradeOverridden";

    /// <summary>
    /// The attempt is one of a teacher who looked at the quiz.
    /// </summary>
    public const string Preview = "Preview";

    /// <summary>
    /// The attempt was made ready by Moodle and never begun.
    /// </summary>
    public const string NotBegun = "NotBegun";

    /// <summary>
    /// The quiz or survey has no question here, so nothing can belong to it.
    /// </summary>
    public const string NoQuestions = "NoQuestions";

    /// <summary>
    /// The answers are kept as readable text only.
    /// </summary>
    public const string AnswersAsText = "AnswersAsText";

    /// <summary>
    /// The attempt was not finished, and nobody can go on with it here.
    /// </summary>
    public const string NotFinished = "NotFinished";

    /// <summary>
    /// The answers are anonymous.
    /// </summary>
    public const string Anonymous = "Anonymous";

    /// <summary>
    /// The person already opened the package here.
    /// </summary>
    public const string StartedHere = "StartedHere";

    /// <summary>
    /// The person had not finished the package and begins at its start.
    /// </summary>
    public const string BeginsAnew = "BeginsAnew";

    /// <summary>
    /// Moodle made the work ready, and the person put nothing in it.
    /// </summary>
    public const string NothingHandedIn = "NothingHandedIn";

    /// <summary>
    /// The person wrote a draft and never handed it in.
    /// </summary>
    public const string DraftNotHandedIn = "DraftNotHandedIn";

    /// <summary>
    /// A grade that came over with the work it is for.
    /// </summary>
    public const string PartOfSubmission = "PartOfSubmission";

    /// <summary>
    /// The work of a team, which each member got.
    /// </summary>
    public const string PartOfTeamWork = "PartOfTeamWork";

    /// <summary>
    /// The work of a team nobody is in.
    /// </summary>
    public const string NoTeamMembers = "NoTeamMembers";

    /// <summary>
    /// A grade the teachers had not released. The values hold its points.
    /// </summary>
    public const string GradeNotReleased = "GradeNotReleased";

    /// <summary>
    /// Work whose graders did not see whose it is.
    /// </summary>
    public const string GradedBlind = "GradedBlind";

    /// <summary>
    /// Files the source does not have. The values hold how many.
    /// </summary>
    public const string FilesMissing = "FilesMissing";

    /// <summary>
    /// A longer time for one person. The values hold until when.
    /// </summary>
    public const string ExtensionNotBrought = "ExtensionNotBrought";

    /// <summary>
    /// The certification that was chosen is not there any more.
    /// </summary>
    public const string CertificationMissing = "CertificationMissing";

    /// <summary>
    /// A competency is part of another one in Moodle and stands on its own here.
    /// </summary>
    public const string CompetencyNested = "CompetencyNested";

    /// <summary>
    /// The source names a competency by its number alone.
    /// </summary>
    public const string CompetencyUnnamed = "CompetencyUnnamed";

    /// <summary>
    /// Completing the course does not complete the competency in Moodle.
    /// </summary>
    public const string CompetencyNotEarned = "CompetencyNotEarned";

    /// <summary>
    /// The person was rated and is not proficient.
    /// </summary>
    public const string NotProficient = "NotProficient";

    /// <summary>
    /// The rating counts in one course alone.
    /// </summary>
    public const string RatedInCourse = "RatedInCourse";

    /// <summary>
    /// No competency of a learning plan has a course.
    /// </summary>
    public const string PlanWithoutCourses = "PlanWithoutCourses";

    /// <summary>
    /// Some competencies of a learning plan have no course that was brought.
    /// </summary>
    public const string PlanCompetenciesLeft = "PlanCompetenciesLeft";

    /// <summary>
    /// A cohort gets the learning plan in Moodle.
    /// </summary>
    public const string PlanOfCohort = "PlanOfCohort";

    /// <summary>
    /// The learning plan was made for one person, without a template.
    /// </summary>
    public const string PlanOfOnePerson = "PlanOfOnePerson";

    /// <summary>
    /// The learning plan is a draft or waits for a review.
    /// </summary>
    public const string PlanNotStarted = "PlanNotStarted";

    /// <summary>
    /// The person already started the path here.
    /// </summary>
    public const string PathStartedHere = "PathStartedHere";

    /// <summary>
    /// It is kept in the archive.
    /// </summary>
    public const string InArchive = "InArchive";

    /// <summary>
    /// It is kept in the archive, and some of its files are not.
    /// </summary>
    public const string InArchiveWithoutFiles = "InArchiveWithoutFiles";

    /// <summary>
    /// Nothing here takes this kind of record. The value is the kind.
    /// </summary>
    public const string KindNotMoved = "KindNotMoved";
}
