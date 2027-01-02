using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// A posting rule posts with the permission of the person who saved it to post, only while they may still sign in
/// and post billing: someone who may only review billing can't make the hourly task post for them.
/// </summary>
internal sealed class BillingPostingRuleAuthorizer : IBillingPostingRuleAuthorizer
{
    private readonly UserPrincipals _principals;
    private readonly IAuthorizationService _authorizationService;

    public BillingPostingRuleAuthorizer(UserPrincipals principals, IAuthorizationService authorizationService)
    {
        _principals = principals;
        _authorizationService = authorizationService;
    }

    public async Task<bool> CanPostAsync(BillingPostingRule rule, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);

        return rule.PostImmediately
            && await _principals.FindEnabledAsync(rule.PostingAuthorizedByUserId) is { } principal
            && await _authorizationService.AuthorizeAsync(principal, InvoicingPermissions.PostBilling);
    }
}
