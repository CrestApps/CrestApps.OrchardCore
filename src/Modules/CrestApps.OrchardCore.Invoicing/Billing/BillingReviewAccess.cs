using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// The customers whose billable work a member of staff may review (plan 16.2): every customer with
/// <see cref="InvoicingPermissions.ReviewBilling"/>, else the accounts they look after with
/// <see cref="InvoicingPermissions.ReviewAccountBilling"/>, the way invoices and agreements scope "my accounts". The
/// billing review queue, its filters, an item's page and every action on items ask it.
/// </summary>
public interface IBillingReviewAccessService
{
    /// <summary>
    /// Gets the accounts whose billable work a user may review.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">The token to stop.</param>
    /// <returns>The scope, or <see langword="null"/> when the user may review no billing.</returns>
    Task<AccountScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);
}

/// <summary>
/// Resolves the billing review scope from the user's permissions and the accounts they look after.
/// </summary>
public sealed class BillingReviewAccessService : IBillingReviewAccessService
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IEnumerable<IAccountScopeService> _accountScopes;

    /// <summary>
    /// Initializes a new instance of the <see cref="BillingReviewAccessService"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="accountScopes">The account scope, registered by the Account Team feature when it is on.</param>
    public BillingReviewAccessService(IAuthorizationService authorizationService, IEnumerable<IAccountScopeService> accountScopes)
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

        if (await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.ReviewBilling))
        {
            return AccountScope.Everything;
        }

        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId) || !await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.ReviewAccountBilling))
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

/// <summary>
/// Applies a billing review scope.
/// </summary>
public static class BillingReviewAccessExtensions
{
    /// <summary>
    /// Gets whether a billable item is billed to an account in the scope.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="item">The item.</param>
    /// <returns><see langword="true"/> when the scope holds the item.</returns>
    public static bool Includes(this AccountScope scope, BillableItem item)
        => scope is not null
            && item is not null
            && (scope.All || (item.Party is { Kind: PartyKinds.Account } party && scope.Includes(party.Id)));

    /// <summary>
    /// Gets the accounts of a scope limited to some accounts, to narrow a <see cref="BillingReviewQuery"/>.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The account ids, or <see langword="null"/> for every customer.</returns>
    public static IReadOnlyCollection<string> AccountIdsOrAll(this AccountScope scope)
        => scope.All ? null : [.. scope.AccountIds];
}

/// <summary>
/// A posting rule posts with the permission of the person who saved it to post, only while they may still post
/// billing: someone who may only review billing can't make the hourly task post for them.
/// </summary>
internal sealed class BillingPostingRuleAuthorizer : IBillingPostingRuleAuthorizer
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IAuthorizationService _authorizationService;

    public BillingPostingRuleAuthorizer(IServiceProvider serviceProvider, IAuthorizationService authorizationService)
    {
        _serviceProvider = serviceProvider;
        _authorizationService = authorizationService;
    }

    public async Task<bool> CanPostAsync(BillingPostingRule rule, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);

        if (!rule.PostImmediately
            || string.IsNullOrEmpty(rule.PostingAuthorizedByUserId)
            || _serviceProvider.GetService<UserManager<IUser>>() is not { } users
            || _serviceProvider.GetService<IUserClaimsPrincipalFactory<IUser>>() is not { } principals
            || await users.FindByIdAsync(rule.PostingAuthorizedByUserId) is not { } user)
        {
            return false;
        }

        return await _authorizationService.AuthorizeAsync(await principals.CreateAsync(user), InvoicingPermissions.PostBilling);
    }
}
