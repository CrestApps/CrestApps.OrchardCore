using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Names the signed-in person who does something.
/// </summary>
internal static class AchOriginationActor
{
    public static (string Name, string Id) Of(IHttpContextAccessor httpContextAccessor)
    {
        var user = httpContextAccessor.HttpContext?.User;

        return user?.Identity?.IsAuthenticated == true
            ? (user.Identity.Name, user.FindFirstValue(ClaimTypes.NameIdentifier))
            : (null, null);
    }
}
