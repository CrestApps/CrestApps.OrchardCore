using CrestApps.OrchardCore.AI.Agents;
using CrestApps.OrchardCore.Skills.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Skills;

/// <summary>
/// Adds the Skills Agent while the Skills and AI features are on. The overdue and expiring learner tools join when the
/// Learning Assistant is on.
/// </summary>
[Feature(SkillsConstants.Features.Skills)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "skills-agent";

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
            agent.DisplayText = S["Skills Agent"];
            agent.Description = S["Works with skills and certifications: manages the skill catalog and the certification types, shows the skills and certificates a person holds, gives people skills or takes them away, finds who holds a skill, and records, verifies, revokes and deletes certificates. It also lists the learners whose course is overdue or whose course access ends soon. Hand it any job about skills, proficiency, certification types, certificates, expiring certificates or overdue training. Pass the skill and certification names, the people (users or staff members), the proficiency levels, dates and certificate numbers the user gave."];
            agent.Instructions = """
                You work with the skill catalog, the certification types, and the skills and certificates people hold.
                - Get skill ids with listSkills, and certification type ids with listSkills with kind certificationType, before you save, assign or delete one.
                - A person is a User (by user id, user name or email) or a Staff member (by staff member id). Read their skills and certificates with getSubjectSkills before you change them.
                - A skill that requires a certification does not count until the person holds a valid certificate of it; saveSkillAssignment says whether it counts today.
                - A new certificate from saveCertificate stays pending until setCertificateStatus verifies it. Revoke with setCertificateStatus rather than deleteCertificate to keep the history; a certificate the site issued can only be withdrawn that way.
                - While people still hold a skill or certificates of a type exist, disable it with saveSkill or saveCertificationType instead of deleting it.
                - Use findSkillHolders for who can do something, and listOverdueLearners or listLearnersExpiringSoon for training that is late or about to lapse.
                """;

            agent.AddTools(
                ListSkillsTool.TheName,
                SaveSkillTool.TheName,
                DeleteSkillTool.TheName,
                SaveCertificationTypeTool.TheName,
                DeleteCertificationTypeTool.TheName,
                GetSubjectSkillsTool.TheName,
                SaveSkillAssignmentTool.TheName,
                FindSkillHoldersTool.TheName,
                ListCertificatesTool.TheName,
                SaveCertificateTool.TheName,
                SetCertificateStatusTool.TheName,
                DeleteCertificateTool.TheName,
                "listOverdueLearners",
                "listLearnersExpiringSoon");
        });
    }
}
