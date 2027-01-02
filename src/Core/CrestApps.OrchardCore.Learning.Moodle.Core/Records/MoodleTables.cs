namespace CrestApps.OrchardCore.Learning.Moodle.Core.Records;

/// <summary>
/// The Moodle tables records are read from, by their names without the prefix.
/// </summary>
public static class MoodleTables
{
    /// <summary>
    /// The accounts.
    /// </summary>
    public const string Users = "user";

    /// <summary>
    /// The values of the profile fields, with the short name of the field as <c>shortname</c>.
    /// </summary>
    public const string UserInfoData = "user_info_data";

    /// <summary>
    /// The roles.
    /// </summary>
    public const string Roles = "role";

    /// <summary>
    /// Who has which role where. The place is in <c>contextlevel</c> and <c>instanceid</c>, which Moodle keeps in its <c>context</c> table.
    /// </summary>
    public const string RoleAssignments = "role_assignments";

    /// <summary>
    /// The course categories.
    /// </summary>
    public const string CourseCategories = "course_categories";

    /// <summary>
    /// The cohorts.
    /// </summary>
    public const string Cohorts = "cohort";

    /// <summary>
    /// The people of each cohort.
    /// </summary>
    public const string CohortMembers = "cohort_members";

    /// <summary>
    /// The courses.
    /// </summary>
    public const string Courses = "course";

    /// <summary>
    /// The activities of each course, with their kind as <c>modulename</c> and their name as <c>name</c>.
    /// </summary>
    public const string CourseModules = "course_modules";

    /// <summary>
    /// The groups of each course.
    /// </summary>
    public const string Groups = "groups";

    /// <summary>
    /// The people of each group.
    /// </summary>
    public const string GroupMembers = "groups_members";

    /// <summary>
    /// The groupings of each course.
    /// </summary>
    public const string Groupings = "groupings";

    /// <summary>
    /// The groups of each grouping.
    /// </summary>
    public const string GroupingGroups = "groupings_groups";

    /// <summary>
    /// The enrolment methods of each course. Their keys are never read.
    /// </summary>
    public const string EnrolmentMethods = "enrol";

    /// <summary>
    /// The people enrolled by each method.
    /// </summary>
    public const string Enrolments = "user_enrolments";

    /// <summary>
    /// The state of each activity for each person.
    /// </summary>
    public const string CourseModuleCompletions = "course_modules_completion";

    /// <summary>
    /// What completes a course.
    /// </summary>
    public const string CourseCompletionCriteria = "course_completion_criteria";

    /// <summary>
    /// When each person completed a course.
    /// </summary>
    public const string CourseCompletions = "course_completions";

    /// <summary>
    /// The grade categories.
    /// </summary>
    public const string GradeCategories = "grade_categories";

    /// <summary>
    /// What is graded: activities, categories, courses and manual items.
    /// </summary>
    public const string GradeItems = "grade_items";

    /// <summary>
    /// The grades.
    /// </summary>
    public const string Grades = "grade_grades";

    /// <summary>
    /// The letters a course gives for grades.
    /// </summary>
    public const string GradeLetters = "grade_letters";

    /// <summary>
    /// The scales.
    /// </summary>
    public const string Scales = "scale";

    /// <summary>
    /// The quizzes.
    /// </summary>
    public const string Quizzes = "quiz";

    /// <summary>
    /// The attempts of quizzes.
    /// </summary>
    public const string QuizAttempts = "quiz_attempts";

    /// <summary>
    /// The grade each person has for a quiz.
    /// </summary>
    public const string QuizGrades = "quiz_grades";

    /// <summary>
    /// The questions of each attempt, with the attempt as <c>quizattemptid</c>.
    /// </summary>
    public const string QuestionAttempts = "question_attempts";

    /// <summary>
    /// What happened to each question of an attempt, step by step.
    /// </summary>
    public const string QuestionAttemptSteps = "question_attempt_steps";

    /// <summary>
    /// What was answered in each step.
    /// </summary>
    public const string QuestionAttemptStepData = "question_attempt_step_data";

    /// <summary>
    /// The SCORM packages.
    /// </summary>
    public const string Packages = "scorm";

    /// <summary>
    /// The parts of SCORM packages.
    /// </summary>
    public const string PackageScos = "scorm_scoes";

    /// <summary>
    /// What SCORM packages kept for each person, in the one table Moodle had for it before version 4.3.
    /// </summary>
    public const string PackageTracks = "scorm_scoes_track";

    /// <summary>
    /// The assignments.
    /// </summary>
    public const string Assignments = "assign";

    /// <summary>
    /// The submissions.
    /// </summary>
    public const string Submissions = "assign_submission";

    /// <summary>
    /// The texts of submissions, known by the id of the submission.
    /// </summary>
    public const string SubmissionTexts = "assignsubmission_onlinetext";

    /// <summary>
    /// The grades of submissions.
    /// </summary>
    public const string SubmissionGrades = "assign_grades";

    /// <summary>
    /// The comments on submissions, known by the id of the grade.
    /// </summary>
    public const string SubmissionFeedback = "assignfeedback_comments";

    /// <summary>
    /// The extensions, locks and marking states of submissions.
    /// </summary>
    public const string SubmissionFlags = "assign_user_flags";

    /// <summary>
    /// The feedback activities.
    /// </summary>
    public const string Feedbacks = "feedback";

    /// <summary>
    /// The questions of feedback activities.
    /// </summary>
    public const string FeedbackItems = "feedback_item";

    /// <summary>
    /// Who answered a feedback activity, and when.
    /// </summary>
    public const string FeedbackCompletions = "feedback_completed";

    /// <summary>
    /// The answers of feedback activities.
    /// </summary>
    public const string FeedbackValues = "feedback_value";

    /// <summary>
    /// The choices.
    /// </summary>
    public const string Choices = "choice";

    /// <summary>
    /// The options of choices.
    /// </summary>
    public const string ChoiceOptions = "choice_options";

    /// <summary>
    /// The answers of choices.
    /// </summary>
    public const string ChoiceAnswers = "choice_answers";

    /// <summary>
    /// The certificates of the custom certificate plug-in.
    /// </summary>
    public const string Certificates = "customcert";

    /// <summary>
    /// The certificates people received.
    /// </summary>
    public const string CertificateIssues = "customcert_issues";

    /// <summary>
    /// The badges.
    /// </summary>
    public const string Badges = "badge";

    /// <summary>
    /// The badges people received.
    /// </summary>
    public const string BadgeIssues = "badge_issued";

    /// <summary>
    /// The competencies.
    /// </summary>
    public const string Competencies = "competency";

    /// <summary>
    /// The competency frameworks.
    /// </summary>
    public const string CompetencyFrameworks = "competency_framework";

    /// <summary>
    /// The competencies of each course.
    /// </summary>
    public const string CourseCompetencies = "competency_coursecomp";

    /// <summary>
    /// The rating of each person for a competency.
    /// </summary>
    public const string UserCompetencies = "competency_usercomp";

    /// <summary>
    /// The rating of each person for a competency in one course.
    /// </summary>
    public const string CourseUserCompetencies = "competency_usercompcourse";

    /// <summary>
    /// The templates of learning plans.
    /// </summary>
    public const string PlanTemplates = "competency_template";

    /// <summary>
    /// The competencies of each template.
    /// </summary>
    public const string PlanTemplateCompetencies = "competency_templatecomp";

    /// <summary>
    /// The cohorts each template is for.
    /// </summary>
    public const string PlanTemplateCohorts = "competency_templatecohort";

    /// <summary>
    /// The learning plans of people.
    /// </summary>
    public const string Plans = "competency_plan";

    /// <summary>
    /// The forums.
    /// </summary>
    public const string Forums = "forum";

    /// <summary>
    /// The discussions of forums.
    /// </summary>
    public const string ForumDiscussions = "forum_discussions";

    /// <summary>
    /// The posts of forums.
    /// </summary>
    public const string ForumPosts = "forum_posts";

    /// <summary>
    /// The glossaries.
    /// </summary>
    public const string Glossaries = "glossary";

    /// <summary>
    /// The entries of glossaries.
    /// </summary>
    public const string GlossaryEntries = "glossary_entries";

    /// <summary>
    /// The wikis.
    /// </summary>
    public const string Wikis = "wiki";

    /// <summary>
    /// The pages of wikis, as they were last saved.
    /// </summary>
    public const string WikiPages = "wiki_pages";

    /// <summary>
    /// The databases.
    /// </summary>
    public const string Databases = "data";

    /// <summary>
    /// The fields of databases.
    /// </summary>
    public const string DatabaseFields = "data_fields";

    /// <summary>
    /// The entries of databases.
    /// </summary>
    public const string DatabaseRecords = "data_records";

    /// <summary>
    /// What the fields of an entry hold.
    /// </summary>
    public const string DatabaseContents = "data_content";

    /// <summary>
    /// The books.
    /// </summary>
    public const string Books = "book";

    /// <summary>
    /// The chapters of books.
    /// </summary>
    public const string BookChapters = "book_chapters";

    /// <summary>
    /// The lessons.
    /// </summary>
    public const string Lessons = "lesson";

    /// <summary>
    /// The pages of lessons.
    /// </summary>
    public const string LessonPages = "lesson_pages";

    /// <summary>
    /// The folders of files.
    /// </summary>
    public const string Folders = "folder";

    /// <summary>
    /// The workshops.
    /// </summary>
    public const string Workshops = "workshop";

    /// <summary>
    /// The external tools.
    /// </summary>
    public const string ExternalTools = "lti";

    /// <summary>
    /// The chats.
    /// </summary>
    public const string Chats = "chat";

    /// <summary>
    /// The surveys whose questions Moodle brings.
    /// </summary>
    public const string PresetSurveys = "survey";

    /// <summary>
    /// The H5P activities.
    /// </summary>
    public const string InteractiveActivities = "h5pactivity";

    /// <summary>
    /// The BigBlueButton meetings.
    /// </summary>
    public const string Meetings = "bigbluebuttonbn";

    /// <summary>
    /// The comments on entries and pages.
    /// </summary>
    public const string Comments = "comments";

    /// <summary>
    /// The files, by content hash and the place they belong to.
    /// </summary>
    public const string Files = "files";

    /// <summary>
    /// The logs, which are only counted.
    /// </summary>
    public const string Logs = "logstore_standard_log";
}
