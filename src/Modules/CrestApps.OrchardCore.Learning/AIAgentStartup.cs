using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Learning.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning;

/// <summary>
/// Adds the Learning admin agent when the Orchard Core AI Agent feature is on: enrollments, learner records and the
/// training that is required of people.
/// </summary>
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
            agent.DisplayText = S["Learning admin agent"];
            agent.Description = S["Works with training and courses: lists who is enrolled in which course, who is overdue and what a person completed, enrolls people or a whole team, approves, suspends, withdraws or completes enrollments and gives more time. It also handles required training: the rules that say which course, path or certificate is required of whom and by when, who still has to do it, and a manager's own team. Hand it any job about courses, training, enrollments, due dates of training or required training. Pass the course, the people or team, and the dates the user gave. Certificates and skills belong to the skills agent."];
            agent.Instructions = """
                You manage training: enrollments, learner records and required training.
                - Give courses by their title and people by their user name or full name; the tools find them. When a tool names several, ask which one is meant.
                - enrollLearners leaves people who are enrolled already, or completed the course, as they are. Say who was enrolled, who was left and why.
                - A one-time enrollment is enrollLearners. Training that is required of a group, now and of whoever joins it later, is a required-training rule: the learningRequirement record kind, read with listRecords and getRecord and changed with saveRecord.
                - The site applies a new or changed rule within the hour, and every enabled rule about once a day after that. To apply it now, call previewRequiredLearning, show the user who is added, released and told, and then call runRequiredLearning with its previewToken.
                - listRequiredLearningPeople says who a rule covers and how far each person is; getTeamRequiredLearning does that for the people who report to the user.
                - You can't exempt anyone from required training. That is done on the rule's page, under 'People', because it needs a reason and may need evidence. Say so.
                - Withdrawing or completing an enrollment can't be undone. Give the user's own reason.
                """;

            agent.AddTools(
                ListEnrollmentsTool.TheName,
                GetLearnerRecordTool.TheName,
                EnrollLearnersTool.TheName,
                SetEnrollmentStatusTool.TheName,
                ExtendEnrollmentTool.TheName,
                "listRequiredLearningPeople",
                "getTeamRequiredLearning",
                "previewRequiredLearning",
                "runRequiredLearning",
                "listRecords",
                "getRecord",
                "saveRecord",
                "listOverdueLearners",
                "listLearnersExpiringSoon");
        });
    }
}
