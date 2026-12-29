using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

internal static class EditedProfileExtensions
{
    /// <summary>
    /// Gets the profile whose page is open. Its editors are about an item of it, which doesn't name the profile.
    /// </summary>
    public static async Task<ThemeProfile> GetEditedProfileAsync(this IHttpContextAccessor httpContextAccessor, IThemeProfileManager profileManager)
        => httpContextAccessor.HttpContext?.GetRouteValue("profileId") is string profileId
            ? await profileManager.GetAsync(profileId)
            : await profileManager.GetCurrentAsync();
}
