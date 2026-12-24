using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Accounts.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Accounts.Drivers;

/// <summary>
/// The Account Membership card of Orchard Core's user editor: the account the user signs in for and their role in it.
/// Which account a user belongs to is the user's own property, so it is chosen here rather than on the account. The
/// membership is still kept in the account's <see cref="AccountMembersPart"/>; the change is made once the user is
/// saved (<see cref="Handlers.UserAccountMembershipEventHandler"/>), so a form that fails validation changes nothing.
/// Only users who manage account members see the card, and they change only accounts they may edit.
/// </summary>
internal sealed class UserAccountMembershipDisplayDriver : DisplayDriver<User>
{
    private static readonly LocalizationSource _accountMembershipSource = LocalizationSource.Create<UserAccountMembershipDisplayDriver>("Account membership");

    private readonly UserAccountMembershipService _membershipService;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public UserAccountMembershipDisplayDriver(
        UserAccountMembershipService membershipService,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<UserAccountMembershipDisplayDriver> stringLocalizer)
    {
        _membershipService = membershipService;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gives the card's fields their own prefix, so they cannot collide with another section of the user editor.
    /// </summary>
    protected override void BuildPrefix(User model, string htmlFieldPrefix)
    {
        Prefix = string.IsNullOrEmpty(htmlFieldPrefix) ? "AccountMembership" : $"{htmlFieldPrefix}.AccountMembership";
    }

    public override async Task<IDisplayResult> EditAsync(User user, BuildEditorContext context)
    {
        if (!await CanManageAsync())
        {
            return null;
        }

        var membership = context.IsNew ? null : await _membershipService.GetAsync(user.UserId);

        return Build(
            membership?.Account.ContentItemId,
            membership?.Account.DisplayText,
            membership?.Member.Role ?? AccountMemberRole.Member,
            membership?.Member.ContactContentItemId);
    }

    public override async Task<IDisplayResult> UpdateAsync(User user, UpdateEditorContext context)
    {
        if (!await CanManageAsync())
        {
            return null;
        }

        var model = new UserAccountMembershipViewModel();

        if (!await context.Updater.TryUpdateModelAsync(model, Prefix) || !model.Rendered)
        {
            return await EditAsync(user, context);
        }

        var accountId = string.IsNullOrWhiteSpace(model.AccountContentItemId) ? null : model.AccountContentItemId.Trim();
        var role = Enum.IsDefined(model.Role) ? model.Role : AccountMemberRole.Member;
        var current = context.IsNew ? null : await _membershipService.GetAsync(user.UserId);
        var currentId = current?.Account.ContentItemId;

        if (string.Equals(accountId, currentId, StringComparison.Ordinal) && (accountId is null || current.Member.Role == role))
        {
            // The same account and role: the member's user name and email are still brought up to date with the user's.
            if (accountId is not null && await CanEditAsync(current.Account))
            {
                _membershipService.SetPending(user, accountId, role);
            }

            return await EditAsync(user, context);
        }

        var key = $"{Prefix}.{nameof(UserAccountMembershipViewModel.AccountContentItemId)}";
        ContentItem account = null;

        if (accountId is not null)
        {
            account = await _membershipService.FindAccountAsync(accountId);

            if (account is null)
            {
                context.Updater.ModelState.AddModelError(key, S["The selected account no longer exists."]);

                return Build(null, null, role, null);
            }

            if (!await CanEditAsync(account))
            {
                context.Updater.ModelState.AddModelError(key, S["You can't change the members of {0}.", account.DisplayText ?? account.ContentItemId]);

                return Build(account.ContentItemId, account.DisplayText, role, null);
            }
        }

        // Moving the user, or taking them out, changes their current account too.
        if (current is not null && !string.Equals(accountId, currentId, StringComparison.Ordinal) && !await CanEditAsync(current.Account))
        {
            context.Updater.ModelState.AddModelError(key, S["This user belongs to {0}, whose members you can't change.", current.Account.DisplayText ?? currentId]);

            return Build(account?.ContentItemId, account?.DisplayText, role, null);
        }

        _membershipService.SetPending(user, accountId, role);

        return Build(account?.ContentItemId, account?.DisplayText, role, accountId == currentId ? current?.Member.ContactContentItemId : null);
    }

    private ShapeResult Build(string accountId, string accountName, AccountMemberRole role, string contactId)
        => Initialize<UserAccountMembershipViewModel>("UserAccountMembership_Edit", model =>
        {
            model.AccountContentItemId = accountId;
            model.AccountDisplayText = string.IsNullOrEmpty(accountId) ? null : accountName ?? accountId;
            model.Role = role;
            model.ContactContentItemId = contactId;
        }).Location(l => l.Zone("Content", "12").Card(_accountMembershipSource, "12"));

    private async Task<bool> CanManageAsync()
        => _httpContextAccessor.HttpContext?.User is { } principal &&
        await _authorizationService.AuthorizeAsync(principal, AccountsPermissions.ManageAccountMembers);

    // The members of an account change with the account, so the account must be one the user may edit, as on its editor.
    private async Task<bool> CanEditAsync(ContentItem account)
        => _httpContextAccessor.HttpContext?.User is { } principal &&
        await _authorizationService.AuthorizeAsync(principal, CommonPermissions.EditContent, account);
}
