using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Extensions;
using Microsoft.Extensions.Logging;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// Lists the permission to get each prompt and to read each resource the site's MCP server offers, the default of
/// their access rules, so a role can be granted one prompt or resource on the roles page.
/// </summary>
internal sealed class McpCapabilityAccessPermissionsProvider : IPermissionProvider
{
    private readonly ICatalog<McpPrompt> _prompts;
    private readonly ICatalog<McpResource> _resources;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpCapabilityAccessPermissionsProvider"/> class.
    /// </summary>
    /// <param name="prompts">The prompts.</param>
    /// <param name="resources">The resources.</param>
    /// <param name="logger">The logger.</param>
    public McpCapabilityAccessPermissionsProvider(
        ICatalog<McpPrompt> prompts,
        ICatalog<McpResource> resources,
        ILogger<McpCapabilityAccessPermissionsProvider> logger)
    {
        _prompts = prompts;
        _resources = resources;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<IEnumerable<Permission>> GetPermissionsAsync()
    {
        var permissions = new List<Permission>
        {
            AIToolAccessPermissions.AccessAnyMcpPrompt,
            AIToolAccessPermissions.AccessAnyMcpResource,
        };

        try
        {
            // A prompt or resource whose rule names other permissions, or opens it to more callers, needs none of its own.
            foreach (var prompt in (await _prompts.GetAllAsync()).Where(prompt => !string.IsNullOrEmpty(prompt.ItemId) &&
                prompt.NeedsOwnPermission(prompt => AIToolAccessPermissions.UsesDefaultPermission(prompt.CreateAccessSubject()), _logger)))
            {
                permissions.Add(AIToolAccessPermissions.CreateMcpPromptPermission(prompt.ItemId, prompt.Prompt?.Name ?? prompt.Name));
            }

            foreach (var resource in (await _resources.GetAllAsync()).Where(resource => !string.IsNullOrEmpty(resource.ItemId) &&
                resource.NeedsOwnPermission(resource => AIToolAccessPermissions.UsesDefaultPermission(resource.CreateAccessSubject()), _logger)))
            {
                permissions.Add(AIToolAccessPermissions.CreateMcpResourcePermission(resource.ItemId, resource.Resource?.Name ?? resource.DisplayText));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while listing the MCP server's prompts and resources to generate their permissions.");
        }

        return permissions;
    }

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes() => [];
}
