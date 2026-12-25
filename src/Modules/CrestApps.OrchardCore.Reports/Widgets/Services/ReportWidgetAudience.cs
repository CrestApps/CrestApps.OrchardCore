using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Reports.Widgets.Services;

/// <summary>
/// The roles a dashboard widget is shown to (WP15-T02). A widget with no roles is shown to everyone who may run its
/// report; one with roles only to the people in one of them.
/// </summary>
internal static class ReportWidgetAudience
{
    /// <summary>
    /// Whether a person is in a widget's audience.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="roles">The widget's roles; empty means everyone.</param>
    public static bool Includes(ClaimsPrincipal user, IReadOnlyCollection<string> roles)
    {
        if (roles is null || roles.Count == 0)
        {
            return true;
        }

        return user?.Claims.Any(claim => claim.Type == ClaimTypes.Role && roles.Contains(claim.Value, StringComparer.OrdinalIgnoreCase)) == true;
    }

    /// <summary>
    /// Keeps the roles that exist, without duplicates, in the order given.
    /// </summary>
    /// <param name="roles">The roles chosen in the editor.</param>
    /// <param name="known">The roles of the site.</param>
    public static string[] Clean(IEnumerable<string> roles, IReadOnlyCollection<string> known)
        => [.. (roles ?? [])
            .Where(role => !string.IsNullOrWhiteSpace(role) && known.Contains(role, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Gets the roles of the site, or none when Roles is off.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    public static async Task<IReadOnlyCollection<string>> GetRoleNamesAsync(IServiceProvider services)
    {
        var roleService = services.GetService<IRoleService>();

        return roleService is null ? [] : [.. (await roleService.GetRoleNamesAsync()).Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Builds the role choices of the widget editor.
    /// </summary>
    /// <param name="known">The roles of the site.</param>
    /// <param name="selected">The widget's roles.</param>
    public static IList<SelectListItem> Options(IReadOnlyCollection<string> known, IReadOnlyCollection<string> selected)
        => [.. known.Select(role => new SelectListItem(role, role, selected?.Contains(role, StringComparer.OrdinalIgnoreCase) == true))];
}
