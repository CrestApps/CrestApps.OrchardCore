using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Agreements.Drivers;

/// <summary>
/// Tells the agreement editors whether the person may see the money of agreements. An editor shown to someone who may
/// not leaves prices out and, when it is saved, keeps the ones stored.
/// </summary>
internal static class AgreementMoney
{
    /// <summary>
    /// Checks <see cref="AgreementsPermissions.ViewAgreementFinancials"/> for the person of the request.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContextAccessor">Gives the request.</param>
    /// <returns>Whether they may see money.</returns>
    public static async Task<bool> CanSeeAgreementMoneyAsync(this IAuthorizationService authorizationService, IHttpContextAccessor httpContextAccessor)
        => httpContextAccessor.HttpContext?.User is { } user && await authorizationService.AuthorizeAsync(user, AgreementsPermissions.ViewAgreementFinancials);
}
