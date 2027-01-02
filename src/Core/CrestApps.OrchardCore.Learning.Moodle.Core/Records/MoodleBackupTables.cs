namespace CrestApps.OrchardCore.Learning.Moodle.Core.Records;

/// <summary>
/// The tables a course backup has rows of, and where.
/// </summary>
internal static class MoodleBackupTables
{
    private const string Course = "{course}";
    private const string Module = "{module}";

    /// <summary>
    /// The value of a column that holds the context of the activity, by which the rows of files name it.
    /// </summary>
    public const string Context = "{context}";

    /// <summary>
    /// Gets the parts, in the order of the tables.
    /// </summary>
    public static IReadOnlyList<MoodleBackupTablePart> Parts { get; } =
    [
        new(MoodleTables.Users, "users.xml", "users/user") { IsShared = true, IsAboutPeople = true, Never = Set("password") },
        new(MoodleTables.UserInfoData, "users.xml", "users/user/custom_fields/custom_field") { IsShared = true, IsAboutPeople = true, Ids = Map(("user", "userid")), Renamed = Map(("field_name", "shortname"), ("field_type", "datatype"), ("field_data", "data")) },
        new(MoodleTables.Roles, "roles.xml", "roles_definition/role") { IsShared = true },
        new(MoodleTables.RoleAssignments, "course/roles.xml", "roles/role_assignments/assignment") { IsAboutPeople = true, Constants = Map(("contextlevel", "50"), ("instanceid", Course), ("courseid", Course)) },
        new(MoodleTables.RoleAssignments, "roles.xml", "roles/role_assignments/assignment") { Module = MoodleBackupTablePart.AnyModule, IsAboutPeople = true, Constants = Map(("contextlevel", "70"), ("instanceid", Module), ("courseid", Course)) },

        // Only the category the course is in: the backup doesn't have the ones above it.
        new(MoodleTables.CourseCategories, "course/course.xml", "course/category") { IsShared = true },
        new(MoodleTables.Courses, "course/course.xml", "course") { Ids = Map(("category", "category")) },
        new(MoodleTables.CourseModules, "module.xml", "module") { Module = MoodleBackupTablePart.AnyModule, Constants = Map(("course", Course)) },

        new(MoodleTables.Groups, "groups.xml", "groups/group") { Constants = Map(("courseid", Course)), Never = Set("enrolmentkey") },
        new(MoodleTables.GroupMembers, "groups.xml", "groups/group/group_members/group_member") { IsAboutPeople = true, Ids = Map(("group", "groupid")), Constants = Map(("courseid", Course)) },
        new(MoodleTables.Groupings, "groups.xml", "groups/groupings/grouping") { Constants = Map(("courseid", Course)) },
        new(MoodleTables.GroupingGroups, "groups.xml", "groups/groupings/grouping/grouping_groups/grouping_group") { Ids = Map(("grouping", "groupingid")), Constants = Map(("courseid", Course)) },

        new(MoodleTables.EnrolmentMethods, "course/enrolments.xml", "enrolments/enrols/enrol") { Constants = Map(("courseid", Course)), Never = Set("password") },
        new(MoodleTables.Enrolments, "course/enrolments.xml", "enrolments/enrols/enrol/user_enrolments/enrolment") { IsAboutPeople = true, Ids = Map(("enrol", "enrolid")), Constants = Map(("courseid", Course)) },

        new(MoodleTables.CourseModuleCompletions, "completion.xml", "completions/completion") { Module = MoodleBackupTablePart.AnyModule, IsAboutPeople = true, Constants = Map(("coursemoduleid", Module), ("courseid", Course)) },
        new(MoodleTables.CourseCompletionCriteria, "completion.xml", "course_completion/course_completion_criteria") { Constants = Map(("course", Course)) },
        new(MoodleTables.CourseCompletions, "completion.xml", "course_completion/course_completions") { IsAboutPeople = true, Constants = Map(("course", Course)) },

        new(MoodleTables.Scales, "scales.xml", "scales_definition/scale") { IsShared = true },
        new(MoodleTables.GradeCategories, "gradebook.xml", "gradebook/grade_categories/grade_category") { Constants = Map(("courseid", Course)) },
        new(MoodleTables.GradeLetters, "gradebook.xml", "gradebook/grade_letters/grade_letter") { Constants = Map(("courseid", Course)) },
        new(MoodleTables.GradeItems, "gradebook.xml", "gradebook/grade_items/grade_item") { Constants = Map(("courseid", Course)) },
        new(MoodleTables.GradeItems, "grades.xml", "activity_gradebook/grade_items/grade_item") { Module = MoodleBackupTablePart.AnyModule, Constants = Map(("courseid", Course), ("coursemoduleid", Module)) },
        new(MoodleTables.Grades, "gradebook.xml", "gradebook/grade_items/grade_item/grade_grades/grade_grade") { IsAboutPeople = true, Ids = Map(("grade_item", "itemid")), Constants = Map(("courseid", Course)) },
        new(MoodleTables.Grades, "grades.xml", "activity_gradebook/grade_items/grade_item/grade_grades/grade_grade") { Module = MoodleBackupTablePart.AnyModule, IsAboutPeople = true, Ids = Map(("grade_item", "itemid")), Constants = Map(("courseid", Course)) },

        Activity(MoodleTables.Quizzes, "quiz"),
        Of("quiz", MoodleTables.QuizAttempts, "attempts/attempt") with { IsAboutPeople = true, Ids = Map(("quiz", "quiz")), Renamed = Map(("attemptnum", "attempt")) },
        Of("quiz", MoodleTables.QuizGrades, "grades/grade") with { IsAboutPeople = true, Ids = Map(("quiz", "quiz")), Renamed = Map(("gradeval", "grade")) },
        Of("quiz", MoodleTables.QuestionAttempts, "attempts/attempt/question_usage/question_attempts/question_attempt") with { IsAboutPeople = true, Ids = Map(("quiz", "quiz"), ("attempt", "quizattemptid"), ("question_usage", "questionusageid")) },
        Of("quiz", MoodleTables.QuestionAttemptSteps, "attempts/attempt/question_usage/question_attempts/question_attempt/steps/step") with { IsAboutPeople = true, Ids = Map(("attempt", "quizattemptid"), ("question_attempt", "questionattemptid")) },
        Of("quiz", MoodleTables.QuestionAttemptStepData, "attempts/attempt/question_usage/question_attempts/question_attempt/steps/step/response/variable") with { IsAboutPeople = true, Ids = Map(("attempt", "quizattemptid"), ("question_attempt", "questionattemptid"), ("step", "attemptstepid")), Key = ["attemptstepid", "name"] },

        Activity(MoodleTables.Packages, "scorm"),
        Of("scorm", MoodleTables.PackageScos, "scoes/sco") with { Ids = Map(("scorm", "scorm")) },
        Of("scorm", MoodleTables.PackageTracks, "scoes/sco/sco_tracks/sco_track") with { IsAboutPeople = true, Ids = Map(("scorm", "scormid"), ("sco", "scoid")) },

        Activity(MoodleTables.Assignments, "assign"),
        Of("assign", MoodleTables.Submissions, "submissions/submission") with { IsAboutPeople = true, Ids = Map(("assign", "assignment")) },
        Of("assign", MoodleTables.SubmissionTexts, "submissions/submission/subplugin_assignsubmission_onlinetext_submission/submission_onlinetext") with { IsAboutPeople = true, Ids = Map(("assign", "assignment"), ("submission", "submission")), Key = ["submission"] },
        Of("assign", MoodleTables.SubmissionGrades, "grades/grade") with { IsAboutPeople = true, Ids = Map(("assign", "assignment")) },
        Of("assign", MoodleTables.SubmissionFeedback, "grades/grade/subplugin_assignfeedback_comments_grade/feedback_comments") with { IsAboutPeople = true, Ids = Map(("assign", "assignment"), ("grade", "grade")), Key = ["grade"] },
        Of("assign", MoodleTables.SubmissionFlags, "userflags/userflag") with { IsAboutPeople = true, Ids = Map(("assign", "assignment")) },

        Activity(MoodleTables.Feedbacks, "feedback"),
        Of("feedback", MoodleTables.FeedbackItems, "items/item") with { Ids = Map(("feedback", "feedback")) },
        Of("feedback", MoodleTables.FeedbackCompletions, "completeds/completed") with { IsAboutPeople = true, Ids = Map(("feedback", "feedback")) },
        Of("feedback", MoodleTables.FeedbackValues, "completeds/completed/values/value") with { IsAboutPeople = true, Ids = Map(("completed", "completed")) },

        Activity(MoodleTables.Choices, "choice"),
        Of("choice", MoodleTables.ChoiceOptions, "options/option") with { Ids = Map(("choice", "choiceid")) },
        Of("choice", MoodleTables.ChoiceAnswers, "answers/answer") with { IsAboutPeople = true, Ids = Map(("choice", "choiceid")) },

        Activity(MoodleTables.Certificates, "customcert"),
        Of("customcert", MoodleTables.CertificateIssues, "issues/issue") with { IsAboutPeople = true, Ids = Map(("customcert", "customcertid")) },

        Activity(MoodleTables.Forums, "forum"),
        Of("forum", MoodleTables.ForumDiscussions, "discussions/discussion") with { IsAboutPeople = true, Ids = Map(("forum", "forum")) },
        Of("forum", MoodleTables.ForumPosts, "discussions/discussion/posts/post") with { IsAboutPeople = true, Ids = Map(("discussion", "discussion")) },

        Activity(MoodleTables.Glossaries, "glossary"),
        Of("glossary", MoodleTables.GlossaryEntries, "entries/entry") with { IsAboutPeople = true, Ids = Map(("glossary", "glossaryid")) },

        Activity(MoodleTables.Wikis, "wiki"),
        Of("wiki", MoodleTables.WikiPages, "subwikis/subwiki/pages/page") with { IsAboutPeople = true, Ids = Map(("subwiki", "subwikiid")) },

        Activity(MoodleTables.Databases, "data"),
        Of("data", MoodleTables.DatabaseFields, "fields/field") with { Ids = Map(("data", "dataid")) },
        Of("data", MoodleTables.DatabaseRecords, "records/record") with { IsAboutPeople = true, Ids = Map(("data", "dataid")) },
        Of("data", MoodleTables.DatabaseContents, "records/record/contents/content") with { IsAboutPeople = true, Ids = Map(("record", "recordid")) },

        Activity(MoodleTables.Books, "book"),
        Of("book", MoodleTables.BookChapters, "chapters/chapter") with { Ids = Map(("book", "bookid")) },

        Activity(MoodleTables.Lessons, "lesson") with { Never = Set("password") },
        Of("lesson", MoodleTables.LessonPages, "pages/page") with { Ids = Map(("lesson", "lessonid")) },

        Activity(MoodleTables.Folders, "folder"),
        Activity(MoodleTables.Workshops, "workshop"),
        Activity(MoodleTables.ExternalTools, "lti") with { Never = Set("password", "resourcekey", "servicesalt") },
        Activity(MoodleTables.Chats, "chat"),
        Activity(MoodleTables.PresetSurveys, "survey"),
        Activity(MoodleTables.InteractiveActivities, "h5pactivity"),
        Activity(MoodleTables.Meetings, "bigbluebuttonbn") with { Never = Set("moderatorpass", "viewerpass") },

        new(MoodleTables.Comments, "comments.xml", "comments/comment") { Module = MoodleBackupTablePart.AnyModule, IsAboutPeople = true, Constants = Map(("coursemoduleid", Module), ("courseid", Course)) },

        new(MoodleTables.Badges, "badges.xml", "badges/badge") { IsShared = true },
        new(MoodleTables.CourseCompetencies, "course/competencies.xml", "course_competencies/competencies/competency") { Constants = Map(("courseid", Course)), Renamed = Map(("id", "competencyid")), Key = ["courseid", "competencyid"] },
        new(MoodleTables.CourseUserCompetencies, "course/competencies.xml", "course_competencies/user_competencies/user_competency") { IsAboutPeople = true, Constants = Map(("courseid", Course)), Key = ["courseid", "userid", "competencyid"] },
        new(MoodleTables.Files, "files.xml", "files/file") { IsShared = true },
    ];

    // The settings of an activity: the row of the table with the name of its kind.
    private static MoodleBackupTablePart Activity(string table, string module)
        => new(table, module + ".xml", "activity/" + module) { Module = module, Constants = Map(("course", Course), ("coursemoduleid", Module), ("contextid", Context)) };

    // The rows inside an activity.
    private static MoodleBackupTablePart Of(string module, string table, string path)
        => new(table, module + ".xml", $"activity/{module}/{path}") { Module = module, Constants = Map(("coursemoduleid", Module), ("courseid", Course)) };

    private static Dictionary<string, string> Map(params (string Key, string Value)[] pairs)
        => pairs.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    private static HashSet<string> Set(params string[] names)
        => new(names, StringComparer.Ordinal);
}
