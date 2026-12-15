using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Accounts.Drivers;

/// <summary>
/// The members of an account: the users who sign in for it, with their role and the contact each is linked to. The
/// account's page and its editor list them; a user's account is chosen on the user's own page (the Account Membership
/// card of the user editor), so the editor's Members tab only lists them, with a link to each user. Only users who
/// manage account members see the tab.
/// </summary>
internal sealed class AccountMembersPartDisplayDriver : ContentPartDisplayDriver<AccountMembersPart>
{
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AccountMembersPartDisplayDriver(
        IContentManager contentManager,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor)
    {
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
    }

    public override IDisplayResult Display(AccountMembersPart part, BuildPartDisplayContext context)
    {
        // The members show on the account's page, in its Overview tab.
        if (context.DisplayType != OrchardCoreConstants.DisplayType.DetailAdmin)
        {
            return null;
        }

        return Initialize<AccountMembersPartViewModel>("AccountMembersPart_Overview", model => FillAsync(model, part))
            .Location(OrchardCoreConstants.DisplayType.DetailAdmin, AccountPageTabs.Location(AccountPageTabs.Overview, "5"));
    }

    public override async Task<IDisplayResult> EditAsync(AccountMembersPart part, BuildPartEditorContext context)
    {
        if (!await CanManageAsync())
        {
            return null;
        }

        return Initialize<AccountMembersPartViewModel>(GetEditorShapeType(context), model => FillAsync(model, part))
            .Location(AccountPageTabs.EditorLocation(AccountPageTabs.Members));
    }

    // The members are not changed here, so a save of the account keeps them as they are.
    public override Task<IDisplayResult> UpdateAsync(AccountMembersPart part, UpdatePartEditorContext context)
        => EditAsync(part, context);

    private async ValueTask FillAsync(AccountMembersPartViewModel model, AccountMembersPart part)
    {
        var members = (part.Members ?? []).Where(member => member is not null).ToList();
        var contactIds = members
            .Select(member => member.ContactContentItemId)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var contacts = contactIds.Length == 0
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : (await _contentManager.GetAsync(contactIds, VersionOptions.Latest))
                .GroupBy(contact => contact.ContentItemId, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First().DisplayText, StringComparer.Ordinal);

        model.Members = [.. members.Select(member => new AccountMemberRowViewModel
        {
            UserId = member.UserId,
            UserName = member.UserName,
            Email = member.Email,
            Role = member.Role,
            ContactContentItemId = member.ContactContentItemId,
            ContactDisplayText = string.IsNullOrEmpty(member.ContactContentItemId) ? null : contacts.GetValueOrDefault(member.ContactContentItemId),
        })];
    }

    private async Task<bool> CanManageAsync()
        => _httpContextAccessor.HttpContext?.User is { } user &&
        await _authorizationService.AuthorizeAsync(user, AccountsPermissions.ManageAccountMembers);
}