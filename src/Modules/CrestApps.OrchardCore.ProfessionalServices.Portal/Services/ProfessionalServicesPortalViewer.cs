namespace CrestApps.OrchardCore.ProfessionalServices.Portal.Services;

/// <summary>
/// Who a signed-in user is to the portal: their account, and whether they administer it.
/// </summary>
/// <param name="UserId">The user.</param>
/// <param name="UserName">Their name.</param>
/// <param name="AccountId">Their account, or <see langword="null"/>.</param>
/// <param name="AccountName">Its name.</param>
/// <param name="IsAdministrator">Whether they are a portal administrator of the account.</param>
public sealed record ProfessionalServicesPortalViewer(string UserId, string UserName, string AccountId, string AccountName, bool IsAdministrator);
