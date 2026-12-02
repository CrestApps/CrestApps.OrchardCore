using CrestApps.OrchardCore.AI.Agent.OpenId;
using CrestApps.OrchardCore.AI.Agent.RateLimits;
using CrestApps.OrchardCore.AI.Agent.Secrets;
using CrestApps.OrchardCore.AI.Agent.Settings;
using CrestApps.OrchardCore.AI.Agent.SharedLinks;
using CrestApps.OrchardCore.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Security Agent. It carries the tools for OpenID Connect, secrets, rate limits and shared links, each while
/// its feature is on, and is listed when any of them is; the site settings tools only support it.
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
            agent.Description = S["Works with the site's security: lists and reads OpenID Connect client applications and scopes, lists secrets without their values, lists rate-limit policies and turns them on or off, lists, revokes and deletes shared links, and reads and changes security settings. Hand it any job about OpenID apps, secrets, rate limits, shared links or security settings. Pass the application, secret, policy or link names and the settings the user gave."];
            agent.Instructions = """
                You work with the site's security setup.
                - OpenID applications and scopes can only be listed and read here, and getOpenIdApplication never returns the client secret.
                - listSecrets never returns a secret's value. Use it to find a secret's name or to spot secrets that are about to expire.
                - Read the policies with listRateLimitPolicies before setRateLimitPolicyEnabled, and change only the ones the job names: a global policy with a low limit can lock everyone out, and disabling one removes that protection.
                - To stop a shared link from working, use revokeSharedLink. deleteSharedLink also deletes what it shared and can't be undone.
                - For security settings, find the group with listSiteSettingsGroups, read it with getSiteSettings, and send only the fields to change to updateSiteSettings.
                """;

            agent.AddTools(
                ListOpenIdApplicationsTool.TheName,
                GetOpenIdApplicationTool.TheName,
                ListOpenIdScopesTool.TheName,
                ListSecretsTool.TheName,
                ListRateLimitPoliciesTool.TheName,
                SetRateLimitPolicyEnabledTool.TheName,
                ListSharedLinksTool.TheName,
                RevokeSharedLinkTool.TheName,
                DeleteSharedLinkTool.TheName);

            agent.AddSupportingTools(
                ListSiteSettingsGroupsTool.TheName,
                GetSiteSettingsTool.TheName,
                UpdateSiteSettingsTool.TheName);
        });
    }
}
