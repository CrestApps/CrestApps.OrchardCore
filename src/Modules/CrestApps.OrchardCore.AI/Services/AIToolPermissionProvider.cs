using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Services;

internal sealed class AIToolPermissionProvider : IPermissionProvider
{
    private readonly static IEnumerable<Permission> _allPermissions =
    [
        AIPermissions.AccessAnyAITool,
    ];

    private readonly AIToolDefinitionOptions _toolDefinitions;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolPermissionProvider"/> class.
    /// </summary>
    /// <param name="toolDefinitions">The tool definitions.</param>
    public AIToolPermissionProvider(
        IOptions<AIToolDefinitionOptions> toolDefinitions)
    {
        _toolDefinitions = toolDefinitions.Value;
    }

    /// <summary>
    /// Retrieves the permissions async.
    /// </summary>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
    {
        var permissions = new List<Permission>(_allPermissions);

        // A tool that declares who may call it is picked and called with that permission, so it needs none of its own. A tool
        // that anyone may call but that asks for approval sends or changes something, so it keeps its own to be picked.
        var toolNames = _toolDefinitions.GetToolsWithoutAccessRule()
            .Concat(_toolDefinitions.Tools.Where(tool => tool.Value.AccessRule?.IsAnonymousSafe == true && tool.Value.RequiresApproval).Select(tool => tool.Key))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var toolName in toolNames)
        {
            permissions.Add(AIPermissions.CreateAIToolPermission(toolName));
        }

        return Task.FromResult<IEnumerable<Permission>>(permissions);
    }

    /// <summary>
    /// Retrieves the default stereotypes.
    /// </summary>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes() =>
    [
        new PermissionStereotype
        {
            Name = OrchardCoreConstants.Roles.Administrator,
            Permissions = _allPermissions,
        },
    ];
}
