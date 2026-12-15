using CrestApps.Core.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning;

/// <summary>
/// Adds the Learning Admin Agent while the Learning and AI Agent features are on: enrollments, one person's learning
/// record, the overdue and expiring learners, cohort links, and class sessions. Tools of a feature that is off (Enrollment
/// by Cohort, Learning Classes) are named by string and skipped.
/// </summary>
[Feature(LearningConstants.Features.Learning)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "learning-admin-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Learning Admin Agent"];
            agent.Description = S["Works with enrollments in courses for learning administrators and course staff: finds and reads enrollments, enrolls people, approves or declines requests, suspends, withdraws, reactivates, completes or extends them, completes an item for a learner, approves a completion that waits for staff, clears reviews, links courses and paths to cohorts, shows one person's learning record, lists overdue learners and learners whose access ends soon, and runs class sessions: their dates, places, cancellations, rosters and attendance. Hand it any job about who is enrolled in what, enrollment requests and changes, a person's training record, or class sessions and attendance. Pass the course, class, person and enrollment number when known."];
            agent.Instructions = """
                You manage enrollments in courses for learning administrators and course staff. Staff see and change only the enrollments of the courses they teach or assist on.
                - Find a course's id by its title or code with findCourses; without a text it lists the courses. listEnrollments with a course's id returns in total how many enrollments that course has: for the counts of several courses, call it once for each, with a pageSize of 1.
                - When the user says me or my, give me as the person: the tools take it as the signed-in user, so never ask for their user name.
                - When several courses have the same title, use the published one; ask only when several are published.
                - Find enrollments with listEnrollments (by course, person, status, number, or NeedsReview); read one with getEnrollment. An enrollment can be named by its id or its number.
                - Enroll people with enrollLearners. Approve or decline requests with approveEnrollment and rejectEnrollment; a decline needs a reason the learner is told.
                - Use setEnrollmentStatus to suspend, withdraw, reactivate or complete, and extendEnrollment for a new access end or due date. Both need a reason.
                - completeCourseItemForLearner marks one item complete as a staff override, with a reason. approveCourseCompletion gives the staff approval a course waits for; getEnrollment says whether it is needed and whether the user may give it.
                - A completed enrollment whose result changed "needs review". getEnrollment lists what the review offers (credits, certificate, credential); deal with those first, then clearEnrollmentReview with a note.
                - setLearningCohorts links a course or path to cohorts; their members are enrolled now and as they join. The list replaces the linked cohorts.
                - getLearnerRecord shows one person's courses. listOverdueLearners and listLearnersExpiringSoon list learners within the user's scope.
                - For a class (an in-person or online course item with sessions): listClassSessions lists its sessions; saveClassSession adds or changes one (moving a booked session tells its learners); cancelClassSession cancels one with a reason the learners are told; getClassSessionRoster shows who has a place and the waitlist; recordClassAttendance marks attendance, which completes the class for those who attended.
                - Dates you give are in the user's time zone ('yyyy-MM-ddTHH:mm'); times come back in it too. Give them as they are.
                - When a tool refuses, say why in plain words; never claim a change that a tool did not make.
                """;

            agent.AddTools(
                "listEnrollments",
                "getEnrollment",
                "enrollLearners",
                "approveEnrollment",
                "rejectEnrollment",
                "setEnrollmentStatus",
                "extendEnrollment",
                "approveCourseCompletion",
                "clearEnrollmentReview",
                "completeCourseItemForLearner",
                "setLearningCohorts",
                "getLearnerRecord",
                "listOverdueLearners",
                "listLearnersExpiringSoon",
                "listClassSessions",
                "getClassSessionRoster",
                "recordClassAttendance",
                "saveClassSession",
                "cancelClassSession");

            agent.AddSupportingTools("findCourses");
        });
    }
}

/// <summary>
/// Adds the My Learning Records Agent while the Learner Pages and AI Agent features are on: the signed-in learner's own
/// transcript, certifications, education credits, external learning, competencies and digital credentials. Tools of a
/// feature that is off (Learning Certifications, Digital Credentials) are named by string and skipped.
/// </summary>
[Feature(LearningConstants.Features.LearnerPages)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class LearnerRecordsAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "my-learning-records-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearnerRecordsAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public LearnerRecordsAgentStartup(IStringLocalizer<LearnerRecordsAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["My Learning Records Agent"];
            agent.Description = S["Works with the signed-in learner's own records of learning: their transcript of completed courses with certificate links, the certifications they earned and when renewal opens, their education credit balances, the external learning they recorded and its review, the competencies their learning gave them, and their digital credentials with the public verification link and whether their name shows on it. It sees only the person who is signed in. Hand it any question a learner asks about what they completed, earned or hold. Pass what the learner named."];
            agent.Instructions = """
                You work with the signed-in learner's own records. You never see or change another person's.
                - getMyTranscript lists completed courses with dates, grades and the links each completion offers (a certificate, a credential).
                - listMyCertifications lists the certifications earned through learning, with their state, number, issue date, and the renewal courses when renewal is open.
                - getMyEducationCredits shows credit balances by type and the external learning recorded with its review state; submitMyExternalLearning records new external learning for review (title, provider, date, credit type, amount). Evidence files are added on the page.
                - listMyCompetencies lists the skills at a level the learner's courses and paths gave them.
                - listMyCredentials lists digital credentials with their status and public verification link; setMyCredentialNameVisibility shows or hides the learner's name on that public page.
                - Times come back in the learner's time zone; give them as they are. Give links as returned.
                """;

            agent.AddTools(
                "getMyTranscript",
                "listMyCertifications",
                "getMyEducationCredits",
                "submitMyExternalLearning",
                "listMyCompetencies",
                "listMyCredentials",
                "setMyCredentialNameVisibility");
        });
    }
}
