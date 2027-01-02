using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Invoicing.Billing;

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
