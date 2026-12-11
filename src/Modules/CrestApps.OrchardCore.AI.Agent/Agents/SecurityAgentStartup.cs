using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.RateLimits;
using CrestApps.OrchardCore.AI.Agent.Secrets;
using CrestApps.OrchardCore.AI.Agent.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Security Agent. It carries the tools for secrets, rate limits and approval policies, each while its feature
/// is on, and is listed when any of them is; the record and site settings tools only support it. The OpenID tools moved
/// to the OpenID Agent and the shared-link tools to the Data Pipelines Agent (issue 1412, O10, O11, O13).
/// </summary>
public sealed class SecurityAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "security-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SecurityAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SecurityAgentStartup(IStringLocalizer<SecurityAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Security Agent"];
            agent.Description = S["Works with the site's security: lists secrets without their values, deletes a secret, moves secrets to another store and moves credentials that features keep in their settings into secrets, lists, creates, changes, copies, turns on or off and deletes rate-limit policies, reads and changes approval policies (who approves pay runs and other money), and reads and changes security settings. It does not manage OpenID apps (the OpenID Agent does) or shared links (the Data Pipelines Agent does). Hand it any job about secrets, rate limits, approval policies or security settings. Pass the secret, store, policy names and the settings the user gave."];
            agent.Instructions = """
                You work with the site's security setup.
                - listSecrets never returns a secret's value. Use it to find a secret's name or store, or to spot secrets that are about to expire. No secret value ever passes through chat: a person types it on the Secrets page.
                - deleteSecret can't be undone and the features that use the secret stop authenticating. moveSecretsToStore moves one or all secrets between writable stores. migrateCredentialsToSecrets first lists what can be moved; move only what the job names.
                - Read the policies with listRateLimitPolicies before saveRateLimitPolicy, setRateLimitPolicyEnabled or deleteRateLimitPolicy, and change only the ones the job names: a global policy with a low limit can lock everyone out, and removing one that protects sign-in takes that protection away. When a tool asks to confirm, tell the person and ask before you call again.
                - Approval policies: read them with listRecords and getRecord and the kind approvalPolicy; change one with saveApprovalPolicy (its stages replace all stages) and delete one with deleteApprovalPolicy.
                - For security settings, find the group with listSiteSettingsGroups, read it with getSiteSettings, and send only the fields to change to updateSiteSettings.
                """;

            agent.AddTools(
                ListSecretsTool.TheName,
                DeleteSecretTool.TheName,
                MoveSecretsToStoreTool.TheName,
                MigrateCredentialsToSecretsTool.TheName,
                ListRateLimitPoliciesTool.TheName,
                SaveRateLimitPolicyTool.TheName,
                SetRateLimitPolicyEnabledTool.TheName,
                DeleteRateLimitPolicyTool.TheName,
                "saveApprovalPolicy",
                "deleteApprovalPolicy");

            agent.AddSupportingTools(
                "listRecords",
                "getRecord",
                ListSiteSettingsGroupsTool.TheName,
                GetSiteSettingsTool.TheName,
                UpdateSiteSettingsTool.TheName);
        });
    }
}
