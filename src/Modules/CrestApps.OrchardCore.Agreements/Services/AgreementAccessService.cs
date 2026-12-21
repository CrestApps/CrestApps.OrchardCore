using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// The accounts whose agreements a user may see (plan 16.2): every account with
/// <see cref="AgreementsPermissions.ViewAgreements"/> (which managing agreements implies), else the accounts they look
/// after with <see cref="AgreementsPermissions.ViewAccountAgreements"/>. Every list, tab and data set of agreements
/// asks it before it reads.
/// </summary>
public interface IAgreementAccessService
{
    /// <summary>
    /// Gets the accounts whose agreements a user may see.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">The token to stop.</param>
    /// <returns>The scope, or <see langword="null"/> when the user may see no agreement.</returns>
    Task<AccountScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);
}

/// <summary>
/// Resolves the agreement scope from the user's permissions and the accounts they look after.
/// </summary>
public sealed class AgreementAccessService : IAgreementAccessService
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IEnumerable<IAccountScopeService> _accountScopes;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementAccessService"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="accountScopes">The account scope, registered by the Account Team feature.</param>
    public AgreementAccessService(IAuthorizationService authorizationService, IEnumerable<IAccountScopeService> accountScopes)
    {
        _authorizationService = authorizationService;
        _accountScopes = accountScopes;
    }

    /// <inheritdoc/>
    public async Task<AccountScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        if (await _authorizationService.AuthorizeAsync(user, AgreementsPermissions.ViewAgreements))
        {
            return AccountScope.Everything;
        }

        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId) || !await _authorizationService.AuthorizeAsync(user, AgreementsPermissions.ViewAccountAgreements))
        {
            return null;
        }

        var accountIds = new List<string>();

        foreach (var accountScope in _accountScopes)
        {
            accountIds.AddRange(await accountScope.GetAccountIdsAsync(userId, cancellationToken));
        }

        return AccountScope.Of(accountIds);
    }
}
