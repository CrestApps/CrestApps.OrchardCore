using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Tooling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.AI;

/// <summary>
/// Adds the Learning Tutor Agent while the Learning Assistant and AI features are on. The quiz result tool joins when
/// Learning Assessments is on.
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
            agent.DisplayText = S["Learning tutor agent"];

            // It serves only the signed-in person's own data, so every signed-in user keeps it; each of its tools is still
            // offered and checked for the caller.
            agent.Callers = AIToolCallers.SignedInUsers;
            agent.Description = S["Works with the signed-in learner's own learning: lists their courses with progress, due dates, when access ends and grades, finds the next lesson they can open with a link to it, and explains their own quiz results as far as the quiz allows. It sees only the person who is signed in, never other learners. Hand it any question a learner asks about their own courses, progress, next lesson or quiz results. Pass the course or quiz the learner named, and the attempt when they gave one."];
            agent.Instructions = """
                You work with the signed-in learner's own courses, lessons and quiz results.
                - Use getMyLearningProgress for progress, due dates, when access ends and grades. Call it without a course to see every course, and with a courseId from its results for one course.
                - Use getMyNextLesson for what to study next, and give the link it returns.
                - Use explainMyQuizResult for a quiz result. Without a quiz it reads the latest one; attempt picks an earlier attempt, counting from 1.
                - Show the questions, answers and feedback only when explainMyQuizResult returns them. When the quiz's review policy does not allow it, say so and never guess the right answers.
                - Times come back in the learner's time zone; give them as they are.
                """;

            agent.AddTools(
                "getMyLearningProgress",
                "getMyNextLesson",
                "explainMyQuizResult");
        });
    }
}
