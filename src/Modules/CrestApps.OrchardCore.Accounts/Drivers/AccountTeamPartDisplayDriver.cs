using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.ViewModels;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Accounts.Drivers;

/// <summary>
/// Picks the staff who look after an account, and shows them on the account page. Only a user with
/// <see cref="AccountsPermissions.ManageAccountTeams"/> sees the pickers and changes the team: being on it opens the
/// account's records to "my accounts", so editing the account is not enough.
/// </summary>
internal sealed class AccountTeamPartDisplayDriver : ContentPartDisplayDriver<AccountTeamPart>
{
    private readonly IStaffDirectory _directory;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    public AccountTeamPartDisplayDriver(
        IStaffDirectory directory,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService)
    {
        _directory = directory;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
    }

    public override IDisplayResult Display(AccountTeamPart part, BuildPartDisplayContext context)
    {
        if (context.DisplayType != OrchardCoreConstants.DisplayType.DetailAdmin)
        {
            return null;
        }

        return Initialize<AccountTeamViewModel>("AccountTeamPart_Overview", async model =>
        {
            var names = await _directory.GetNamesAsync(part.TeamStaffIds.Append(part.OwnerStaffId));

            model.OwnerName = part.OwnerStaffId is { } owner ? names.GetValueOrDefault(owner) : null;
            model.OwnerStaffId = part.OwnerStaffId;
            model.Team = part.TeamStaffIds.Where(names.ContainsKey).Select(id => new KeyValuePair<string, string>(id, names[id])).ToList();
        }).Location(OrchardCoreConstants.DisplayType.DetailAdmin, AccountPageTabs.Location(AccountPageTabs.Overview, "7"));
    }

    public override IDisplayResult Edit(AccountTeamPart part, BuildPartEditorContext context)
        => Initialize<AccountTeamEditViewModel>(GetEditorShapeType(context), model =>
        {
            model.OwnerStaffId = part.OwnerStaffId;
            model.TeamStaffIds = [.. part.TeamStaffIds];
        }).RenderWhen(CanManageAsync);

    public override async Task<IDisplayResult> UpdateAsync(AccountTeamPart part, UpdatePartEditorContext context)
    {
        // Without the permission the posted team is ignored and the saved one kept.
        if (!await CanManageAsync())
        {
            return Edit(part, context);
        }

        var model = new AccountTeamEditViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        part.OwnerStaffId = string.IsNullOrWhiteSpace(model.OwnerStaffId) ? null : model.OwnerStaffId.Trim();
        part.TeamStaffIds = [.. (model.TeamStaffIds ?? [])
            .SelectMany(id => (id ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(id => id != part.OwnerStaffId)
            .Distinct(StringComparer.Ordinal)];

        return Edit(part, context);
    }

    private Task<bool> CanManageAsync()
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AccountsPermissions.ManageAccountTeams);
}
