using CrestApps.Core.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.AI;

/// <summary>
/// Adds the Learning Tutor Agent while the Learning Assistant and AI features are on: the learner's own courses, catalog
/// and self-enrollment, required learning, classes and coursework. Tools of a feature that is off are named by string and
/// skipped (the quiz result tool needs Learning Assessments, for example).
/// </summary>
[Feature(LearningAIConstants.Features.Assistant)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "learning-tutor-agent";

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
            agent.DisplayText = S["Learning Tutor Agent"];
            agent.Description = S["Works with the signed-in learner's own learning: lists their courses with progress, due dates, when access ends and grades, finds the next lesson they can open, marks an item done, explains their own quiz results as far as the quiz allows, searches the course catalog and enrolls them in a course that takes it, shows what is required of them and starts a learning path they may start, registers them for a class session or its waitlist and gives up or accepts a place, and hands in text-only coursework and shows its feedback. It sees only the person who is signed in, never other learners. Hand it any question a learner asks about their courses, progress, next lesson, quiz results, enrolling, required learning, classes or coursework. Pass the course, item, class or quiz the learner named."];
            agent.Instructions = """
                You work with the signed-in learner's own learning. You never see or change another learner's.
                - Use getMyLearningProgress for progress, due dates, when access ends and grades. Call it without a course to see every course, and with a courseId from its results for one course.
                - Use getMyNextLesson for what to study next, and give the link it returns. markMyCourseItemDone marks an item done when it is completed by marking it done.
                - Use explainMyQuizResult for a quiz result. Without a quiz it reads the latest one; attempt picks an earlier attempt, counting from 1. Show the questions, answers and feedback only when it returns them; when the quiz's review policy does not allow it, say so and never guess the right answers.
                - searchCourseCatalog finds courses and says whether the learner can enroll. enrollMeInCourse enrolls them, or sends a request staff approve. Never ask for or accept an enrollment key in the chat: for a course that needs one, give the course link so the learner types the key on its page.
                - getMyRequiredLearning shows what is required of the learner with due dates, and their learning paths; startMyLearningPath starts a path that allows self-start.
                - For a class: listMyClassSessions shows its sessions, places left, the registration window and the learner's own place; registerMeForClassSession registers them, or puts them on the waitlist when full; acceptMyClassPlace accepts a place offered from the waitlist; cancelMyClassRegistration gives up their place or waitlist spot.
                - getMyCourseworkFeedback shows the learner's submissions with status, grade and feedback; submitMyCoursework hands in text-only coursework. Files are handed in on the page.
                - Transcripts, certifications, credits and credentials belong to my-learning-records-agent.
                - Times come back in the learner's time zone; give them as they are.
                """;

            agent.AddTools(
                "getMyLearningProgress",
                "getMyNextLesson",
                "explainMyQuizResult",
                "markMyCourseItemDone",
                "searchCourseCatalog",
                "enrollMeInCourse",
                "getMyRequiredLearning",
                "startMyLearningPath",
                "listMyClassSessions",
                "registerMeForClassSession",
                "acceptMyClassPlace",
                "cancelMyClassRegistration",
                "getMyCourseworkFeedback",
                "submitMyCoursework");
        });
    }
}
