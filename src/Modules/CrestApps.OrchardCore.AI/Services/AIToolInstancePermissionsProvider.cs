using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Services;

/// <summary>
/// Provides the permissions used to manage AI tool instances, along with a dynamic access permission for
/// every configured instance so access can be granted to the AI model on a per-role basis.
/// </summary>
internal sealed class AIToolInstancePermissionsProvider : IPermissionProvider
{
    private static readonly IEnumerable<Permission> _allPermissions =
    [
        AIPermissions.ManageAIToolInstances,
        AIPermissions.ManageAIToolInstancesCreatedByOthers,
    ];

    private readonly ISourceCatalog<AIToolInstance> _instancesCatalog;
    private readonly AIOptions _aiOptions;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolInstancePermissionsProvider"/> class.
    /// </summary>
    /// <param name="instancesCatalog">The tool instances catalog.</param>
    /// <param name="aiOptions">The AI options, which hold what each instance source requires.</param>
    /// <param name="logger">The logger.</param>
    public AIToolInstancePermissionsProvider(
        ISourceCatalog<AIToolInstance> instancesCatalog,
        IOptions<AIOptions> aiOptions,
        ILogger<AIToolInstancePermissionsProvider> logger)
    {
        _instancesCatalog = instancesCatalog;
        _aiOptions = aiOptions.Value;
        _logger = logger;
    }

    /// <summary>
    /// Retrieves the permissions, including the access permission of every instance whose rule falls back to it. An
    /// instance whose rule names other permissions, or opens it to signed-in users or anyone, needs none of its own.
    /// </summary>
    public async Task<IEnumerable<Permission>> GetPermissionsAsync()
    {
        var permissions = new List<Permission>(_allPermissions);

        try
        {
            foreach (var instance in await _instancesCatalog.GetAllAsync())
            {
                if (instance.NeedsOwnPermission(instance => _aiOptions.GetEffectiveAccess(instance).Rule.DefaultPermissionResource is not null, _logger))
                {
                    permissions.Add(AIPermissions.CreateAIToolPermission(instance.GetFunctionName()));
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while retrieving AI tool instances to generate permissions.");
        }

        return permissions;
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
