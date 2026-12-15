using CrestApps.Core.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Assessments;

/// <summary>
/// Adds the Learning Grading Agent while Learning Assessments and the AI Agent feature are on: the grading queue, the
/// gradebook, coursework grading, AI score suggestions, grade scales, xAPI statements, and the quiz grading and
/// accommodation tools of Surveys. Tools of a feature that is off (Gradebook, Coursework, the Learning Record Store, the
/// Learning Authoring Assistant, Surveys) are named by string and skipped.
/// </summary>
[Feature(AssessmentsConstants.Features.Assessments)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "learning-grading-agent";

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
            agent.DisplayText = S["Learning Grading Agent"];
            agent.Description = S["Works with grading in courses for graders, instructors and learning administrators: lists the work waiting to be graded, shows a course's gradebook, reads, grades, returns and signs off coursework, suggests a score for a grader to confirm, grades quiz answers and grants quiz accommodations, keeps the grade scales, and reads the xAPI learning statements. Hand it any job about grading learners' work, grades, gradebooks, grade scales or learning statements. Pass the course, the coursework or quiz, the learner and the submission when known."];
            agent.Instructions = """
                You grade learners' work for graders, instructors and learning administrators. Nobody grades their own work, and course staff work only on their own courses.
                - listGradingQueue lists what waits to be graded, oldest first, with a link to each. getCourseGradebook shows a course's gradebook, on a grade scale when one is named.
                - Coursework: listCourseworkSubmissions lists the submissions of a coursework item; getCourseworkSubmission reads one (text, file names, rubric, earlier grades and feedback; never file contents).
                - gradeCourseworkSubmission grades by rubric levels or by points, with feedback. Grading work that is already graded needs Override grades and a reason; the earlier grade is kept. returnCourseworkSubmission sends work back to the learner to hand in again, with feedback. startCourseworkSignOff opens a sign-off for a learner on coursework that takes no hand-in, ready to grade.
                - suggestSubmissionScore asks the AI for a score and feedback for one submission. Show it to the grader as a suggestion; grade only after the grader agrees, and the grade then records that AI helped.
                - Quizzes are surveys: listSurveyGradingQueue and gradeSurveyResponse grade open answers; grantSurveyAccommodation and listSurveyAccommodations give a learner more time or attempts.
                - Grade scales are records of the kind gradeScale: listRecords, getRecord, saveRecord and deleteRecord with kind gradeScale. A scale has a unique name and bands (lowest percentage, label, passing) that go down to 0%.
                - listLearningStatements and getLearningStatement read the xAPI statements that packages and tools sent (actor, verb, activity, registration, dates).
                - Times come back in the user's time zone; give them as they are. When a tool refuses, say why; never claim a grade that a tool did not save.
                """;

            agent.AddTools(
                "listGradingQueue",
                "getCourseGradebook",
                "listCourseworkSubmissions",
                "getCourseworkSubmission",
                "gradeCourseworkSubmission",
                "returnCourseworkSubmission",
                "startCourseworkSignOff",
                "suggestSubmissionScore",
                "listSurveyGradingQueue",
                "gradeSurveyResponse",
                "grantSurveyAccommodation",
                "listSurveyAccommodations",
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord",
                "listLearningStatements",
                "getLearningStatement");

            agent.AddSupportingTools("findCourses", "getCourse");
        });
    }
}
