using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.OpenId;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the OpenID Agent with the AI Agent feature (issue 1412, O10): OpenID Connect client applications and scopes,
/// and the OpenID server and validation settings. It took the three OpenID tools from the Security Agent; each tool
/// joins when its OpenID feature is on.
/// </summary>
public sealed class OpenIdAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "openid-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenIdAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OpenIdAgentStartup(IStringLocalizer<OpenIdAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["OpenID Agent"];
            agent.Description = S["Works with the site's OpenID Connect setup: lists, reads, creates, changes and deletes OpenID client applications (type, flows, endpoints, redirect URIs, scopes, roles, PKCE and consent), lists, creates, changes and deletes OpenID scopes, and reads and changes the OpenID server settings (endpoints, flows, token formats, authority) and validation settings. It never reads or sets a client secret. Hand it any job about OpenID apps, OpenID clients, scopes or the OpenID server. Pass the client ids, scope names and the settings the user gave."];
            agent.Instructions = """
                You work with the site's OpenID Connect applications, scopes and server settings.
                - Read an application with getOpenIdApplication before you change it with saveOpenIdApplication. Lists you send replace the current ones, so include the values the job keeps.
                - A client secret never passes through chat: an existing confidential client keeps its secret, and a new confidential client is created by a person on the OpenID Applications page.
                - Deleting an application or a scope can't be undone, and every app that uses it stops working. Do it only when the job asks.
                - Read the settings with getOpenIdServerSettings (kind server or validation) and send only the settings to change to saveOpenIdServerSettings: a wrong value can stop every app from signing in.
                """;

            agent.AddTools(
                ListOpenIdApplicationsTool.TheName,
                GetOpenIdApplicationTool.TheName,
                SaveOpenIdApplicationTool.TheName,
                DeleteOpenIdApplicationTool.TheName,
                ListOpenIdScopesTool.TheName,
                SaveOpenIdScopeTool.TheName,
                DeleteOpenIdScopeTool.TheName,
                GetOpenIdServerSettingsTool.TheName,
                SaveOpenIdServerSettingsTool.TheName);
        });
    }
}
