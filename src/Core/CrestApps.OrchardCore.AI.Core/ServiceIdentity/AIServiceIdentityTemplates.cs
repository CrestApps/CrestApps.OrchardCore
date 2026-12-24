using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// A profile made from a template gets the template's "Run post-session tasks as" role only when the person creating it
/// may choose that role; otherwise it starts on the visitor. A recipe that creates profiles from templates is trusted
/// and does not call this.
/// </summary>
public static class AIServiceIdentityTemplates
{
    /// <summary>
    /// Clears the role a profile got from its template when the creator may not choose it.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="profile">The profile made from the template.</param>
    /// <param name="creator">The person creating it, or the caller of the AI tool.</param>
    /// <returns><see langword="true"/> when the role was cleared.</returns>
    public static async Task<bool> KeepOnlyChoosableRoleAsync(IServiceProvider services, AIProfile profile, ClaimsPrincipal creator)
    {
        ArgumentNullException.ThrowIfNull(services);

        var roleName = profile?.GetSettings<AIServiceIdentitySettings>()?.RoleName;

        if (string.IsNullOrWhiteSpace(roleName))
        {
            return false;
        }

        var roles = services.GetService<AIServiceIdentityRoles>();

        if (roles is not null && await roles.CanChooseAsync(creator, roleName))
        {
            return false;
        }

        profile.AlterSettings<AIServiceIdentitySettings>(settings => settings.RoleName = null);
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(typeof(AIServiceIdentityTemplates));

        if (logger?.IsEnabled(LogLevel.Information) == true)
        {
            logger.LogInformation(
                "The template of the new AI profile '{ProfileName}' runs post-session tasks as the role '{RoleName}', which its creator may not choose, so the profile starts on the visitor.",
                profile.Name.SanitizeLogValue(),
                roleName.SanitizeLogValue());
        }

        return true;
    }
}
