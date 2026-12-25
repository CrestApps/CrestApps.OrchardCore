using System.Globalization;
using CrestApps.Core.AI.Tooling;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// The permissions that decide who may call a tool configured as data (a tool instance, an agent, a remote MCP or A2A
/// connection, a prompt or a resource of the site's MCP server) when its access rule is left on the default
/// permission. Each record gets a permission of its own, implied by an "any" permission, as content types do.
/// </summary>
public static class AIToolAccessPermissions
{
    /// <summary>
    /// Gets the security-critical permission to call the tools of every remote MCP connection.
    /// </summary>
    public static readonly Permission AccessAnyMcpConnection = new("AccessAnyMcpConnection", LocalizationSource.Create("Access the tools of any MCP connection", typeof(AIToolAccessPermissions)), [], isSecurityCritical: true);

    /// <summary>
    /// Gets the security-critical permission to call every remote agent of an A2A connection.
    /// </summary>
    public static readonly Permission AccessAnyA2AConnection = new("AccessAnyA2AConnection", LocalizationSource.Create("Access the agents of any A2A connection", typeof(AIToolAccessPermissions)), [], isSecurityCritical: true);

    /// <summary>
    /// Gets the permission to get every prompt the site's MCP server offers.
    /// </summary>
    public static readonly Permission AccessAnyMcpPrompt = new("AccessAnyMcpPrompt", LocalizationSource.Create("Access any MCP server prompt", typeof(AIToolAccessPermissions)));

    /// <summary>
    /// Gets the permission to read every resource the site's MCP server offers.
    /// </summary>
    public static readonly Permission AccessAnyMcpResource = new("AccessAnyMcpResource", LocalizationSource.Create("Access any MCP server resource", typeof(AIToolAccessPermissions)));

    private static readonly Permission _accessMcpConnectionTemplate = new("AccessMcpConnection_{0}", LocalizationSource.Create("Access the tools of MCP connection - {0}", typeof(AIToolAccessPermissions)), [AccessAnyMcpConnection]);

    private static readonly Permission _accessA2AConnectionTemplate = new("AccessA2AConnection_{0}", LocalizationSource.Create("Access the agents of A2A connection - {0}", typeof(AIToolAccessPermissions)), [AccessAnyA2AConnection]);

    private static readonly Permission _accessMcpPromptTemplate = new("AccessMcpPrompt_{0}", LocalizationSource.Create("Access MCP server prompt - {0}", typeof(AIToolAccessPermissions)), [AccessAnyMcpPrompt]);

    private static readonly Permission _accessMcpResourceTemplate = new("AccessMcpResource_{0}", LocalizationSource.Create("Access MCP server resource - {0}", typeof(AIToolAccessPermissions)), [AccessAnyMcpResource]);

    /// <summary>
    /// Creates the permission to call the tools of one remote MCP connection.
    /// </summary>
    /// <param name="connectionId">The id of the connection, which names the permission so a new title keeps its grants.</param>
    /// <param name="displayText">The title people see, used in the description; the id when empty.</param>
    /// <returns>The permission.</returns>
    public static Permission CreateMcpConnectionPermission(string connectionId, string displayText = null)
        => Create(_accessMcpConnectionTemplate, connectionId, displayText);

    /// <summary>
    /// Creates the permission to call the remote agents of one A2A connection.
    /// </summary>
    /// <param name="connectionId">The id of the connection, which names the permission so a new title keeps its grants.</param>
    /// <param name="displayText">The title people see, used in the description; the id when empty.</param>
    /// <returns>The permission.</returns>
    public static Permission CreateA2AConnectionPermission(string connectionId, string displayText = null)
        => Create(_accessA2AConnectionTemplate, connectionId, displayText);

    /// <summary>
    /// Creates the permission to get one prompt of the site's MCP server.
    /// </summary>
    /// <param name="promptId">The id of the prompt, which names the permission.</param>
    /// <param name="displayText">The name people see, used in the description; the id when empty.</param>
    /// <returns>The permission.</returns>
    public static Permission CreateMcpPromptPermission(string promptId, string displayText = null)
        => Create(_accessMcpPromptTemplate, promptId, displayText);

    /// <summary>
    /// Creates the permission to read one resource of the site's MCP server.
    /// </summary>
    /// <param name="resourceId">The id of the resource, which names the permission.</param>
    /// <param name="displayText">The name people see, used in the description; the id when empty.</param>
    /// <returns>The permission.</returns>
    public static Permission CreateMcpResourcePermission(string resourceId, string displayText = null)
        => Create(_accessMcpResourceTemplate, resourceId, displayText);

    /// <summary>
    /// Gets the permission that grants every record of a type, which is also what an editor needs to open a record's
    /// rule to more callers, lower what it says the record does, or turn its approval off.
    /// </summary>
    /// <param name="type">The type of record.</param>
    /// <returns>The permission, or <see langword="null"/> for a type that has none.</returns>
    public static Permission GetAnyPermission(AIToolAccessResourceType type)
        => type switch
        {
            AIToolAccessResourceType.ToolInstance => AIPermissions.AccessAnyAITool,
            AIToolAccessResourceType.AgentProfile => AIPermissions.AccessAnyAIAgent,
            AIToolAccessResourceType.McpConnection => AccessAnyMcpConnection,
            AIToolAccessResourceType.A2AConnection => AccessAnyA2AConnection,
            AIToolAccessResourceType.McpPrompt => AccessAnyMcpPrompt,
            AIToolAccessResourceType.McpResource => AccessAnyMcpResource,
            _ => null,
        };

    /// <summary>
    /// Creates the default permission of a record whose access rule is left on <see cref="AIToolCallers.Default"/>.
    /// </summary>
    /// <param name="resource">The record.</param>
    /// <returns>The permission, or <see langword="null"/> when the record has no id or name to name it by.</returns>
    public static Permission CreateDefaultPermission(AIToolAccessResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);

        switch (resource.Type)
        {
            case AIToolAccessResourceType.ToolInstance:
                if (string.IsNullOrEmpty(resource.Id) && string.IsNullOrEmpty(resource.Name))
                {
                    return null;
                }

                // Instances have always been granted by the function name the model sees (AccessAITool_{name}), so
                // the default keeps every grant a role already has. An instance's name cannot change once created.
                return AIPermissions.CreateAIToolPermission(new AIToolInstance
                {
                    ItemId = resource.Id,
                    Name = resource.Name,
                }.GetFunctionName());

            case AIToolAccessResourceType.AgentProfile:
                return string.IsNullOrEmpty(resource.Name)
                    ? null
                    : AIPermissions.CreateAIAgentPermission(resource.Name);

            case AIToolAccessResourceType.McpConnection:
                return string.IsNullOrEmpty(resource.Id) ? null : CreateMcpConnectionPermission(resource.Id, resource.Name);

            case AIToolAccessResourceType.A2AConnection:
                return string.IsNullOrEmpty(resource.Id) ? null : CreateA2AConnectionPermission(resource.Id, resource.Name);

            case AIToolAccessResourceType.McpPrompt:
                return string.IsNullOrEmpty(resource.Id) ? null : CreateMcpPromptPermission(resource.Id, resource.Name);

            case AIToolAccessResourceType.McpResource:
                return string.IsNullOrEmpty(resource.Id) ? null : CreateMcpResourcePermission(resource.Id, resource.Name);

            default:
                // A kind of record no version of this module knows lets nobody in.
                return null;
        }
    }

    /// <summary>
    /// Determines whether a record's rule falls back to the record's own permission: it is left on
    /// <see cref="AIToolCallers.Default"/>, names no permission, or opens a record to anyone that may never be. Only then
    /// does the record need its own permission, so it is listed for roles only then.
    /// </summary>
    /// <param name="subject">The access subject of the record.</param>
    /// <returns><see langword="true"/> when the rule uses the record's own permission.</returns>
    public static bool UsesDefaultPermission(AIToolAccessSubject subject)
        => subject?.Rule?.DefaultPermissionResource is not null;

    private static Permission Create(Permission template, string id, string displayText)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);

        // The description is the template's text with a name filled in at run time, so it cannot be extracted.
#pragma warning disable OCLOC103 // The value of the localization source is not a compile-time constant
        return new Permission(
            string.Format(CultureInfo.InvariantCulture, template.Name, id),
            LocalizationSource.Create(string.Format(CultureInfo.CurrentCulture, template.Description?.Value, string.IsNullOrWhiteSpace(displayText) ? id : displayText), typeof(AIToolAccessPermissions)),
            template.ImpliedBy ?? []);
#pragma warning restore OCLOC103
    }
}
