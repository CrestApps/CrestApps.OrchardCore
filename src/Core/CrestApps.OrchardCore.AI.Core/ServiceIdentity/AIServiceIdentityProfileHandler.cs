using CrestApps.Core.AI.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// Keeps the post-session role of an AI profile to a role that may be used, whatever saves the profile: the editor, the
/// Profiles API, the Profile Builder, a recipe or a deployment. A role that is gone, the Administrator role or a role that
/// holds the site owner permission is cleared and logged, so the tasks run as a visitor.
/// </summary>
/// <remarks>
/// Who may choose a role is checked by the editors, which know the person editing. A recipe or a deployment is trusted
/// as whoever may run it.
/// </remarks>
public sealed class AIServiceIdentityProfileHandler : CatalogEntryHandlerBase<AIProfile>
{
    // The roles reach the permission providers, and one of them reads the profiles: taking the roles in the
    // constructor would make the profile manager depend on itself.
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIServiceIdentityProfileHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The services, which give the roles when a profile names one.</param>
    /// <param name="logger">The logger.</param>
    public AIServiceIdentityProfileHandler(
        IServiceProvider serviceProvider,
        ILogger<AIServiceIdentityProfileHandler> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    public override async Task ValidatingAsync(ValidatingContext<AIProfile> context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var roleName = context.Model?.GetSettings<AIServiceIdentitySettings>()?.RoleName;

        if (string.IsNullOrWhiteSpace(roleName) || await _serviceProvider.GetRequiredService<AIServiceIdentityRoles>().IsUsableAsync(roleName))
        {
            return;
        }

        _logger.LogWarning(
            "The AI profile '{ProfileName}' named the role '{RoleName}' for its post-session tasks, which may not be used. The tasks run as a visitor.",
            context.Model.Name,
            roleName);

        context.Model.AlterSettings<AIServiceIdentitySettings>(settings => settings.RoleName = null);
    }
}
