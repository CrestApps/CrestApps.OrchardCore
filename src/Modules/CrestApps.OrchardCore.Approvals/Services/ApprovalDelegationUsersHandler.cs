using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Approvals.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Approvals.Services;

/// <summary>
/// Refuses an approval delegation whose approver or delegate is not a user of the site, and shows both by their
/// current user names. It runs whether the delegation is saved from the editor or imported by a recipe, so both are
/// held to the same rules.
/// </summary>
internal sealed class ApprovalDelegationUsersHandler : CatalogEntryHandlerBase<ApprovalDelegation>
{
    private readonly UserManager<IUser> _userManager;

    internal readonly IStringLocalizer S;

    public ApprovalDelegationUsersHandler(
        UserManager<IUser> userManager,
        IStringLocalizer<ApprovalDelegationUsersHandler> stringLocalizer)
    {
        _userManager = userManager;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<ApprovalDelegation> context, CancellationToken cancellationToken = default)
    {
        var delegation = context.Model;

        if (!string.IsNullOrWhiteSpace(delegation.DelegatorUserId))
        {
            if (await _userManager.FindByIdAsync(delegation.DelegatorUserId) is { } delegator)
            {
                delegation.DelegatorName = delegator.UserName;
            }
            else
            {
                context.Result.Fail(new ValidationResult(S["The person whose approvals are handed over doesn't exist."], [nameof(ApprovalDelegation.DelegatorUserId)]));
            }
        }

        if (!string.IsNullOrWhiteSpace(delegation.DelegateUserId))
        {
            if (await _userManager.FindByIdAsync(delegation.DelegateUserId) is { } substitute)
            {
                delegation.DelegateName = substitute.UserName;
            }
            else
            {
                context.Result.Fail(new ValidationResult(S["The person who decides in their place doesn't exist."], [nameof(ApprovalDelegation.DelegateUserId)]));
            }
        }
    }
}
