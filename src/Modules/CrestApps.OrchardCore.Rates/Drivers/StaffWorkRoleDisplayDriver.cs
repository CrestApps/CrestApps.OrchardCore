using CrestApps.Core;
using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.ViewModels;
using CrestApps.OrchardCore.Staff.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Rates.Drivers;

/// <summary>
/// The Rates card of the staff member's editor: the work role the person bills as when a piece of work names none.
/// Only people who manage rates see and change it.
/// </summary>
internal sealed class StaffWorkRoleDisplayDriver : DisplayDriver<StaffMember>
{
    private static readonly LocalizationSource _ratesSource = LocalizationSource.Create<StaffWorkRoleDisplayDriver>("Rates");

    internal const string DriverPrefix = "StaffWorkRole";

    private readonly WorkRoleStore _workRoles;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public StaffWorkRoleDisplayDriver(
        WorkRoleStore workRoles,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<StaffWorkRoleDisplayDriver> stringLocalizer)
    {
        _workRoles = workRoles;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    protected override void BuildPrefix(StaffMember model, string htmlFieldPrefix)
    {
        Prefix = string.IsNullOrEmpty(htmlFieldPrefix) ? DriverPrefix : $"{htmlFieldPrefix}.{DriverPrefix}";
    }

    public override async Task<IDisplayResult> EditAsync(StaffMember staff, BuildEditorContext context)
    {
        if (!await CanManageAsync())
        {
            return null;
        }

        return await EditorAsync(GetRoleId(staff));
    }

    public override async Task<IDisplayResult> UpdateAsync(StaffMember staff, UpdateEditorContext context)
    {
        if (!await CanManageAsync())
        {
            return null;
        }

        var model = new StaffWorkRoleViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var roleId = string.IsNullOrWhiteSpace(model.DefaultWorkRoleId) ? null : model.DefaultWorkRoleId.Trim();

        // A role turned off since it was chosen stays chosen; a new choice must be an active role.
        if (roleId is not null && roleId != GetRoleId(staff) && await _workRoles.FindByIdAsync(roleId) is not { Active: true })
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(StaffWorkRoleViewModel.DefaultWorkRoleId), S["Choose an active work role."]);
        }
        else
        {
            staff.Put(new StaffWorkRole { DefaultWorkRoleId = roleId });
        }

        return await EditorAsync(roleId);
    }

    internal static string GetRoleId(StaffMember staff)
        => staff.TryGet<StaffWorkRole>(out var saved) ? saved.DefaultWorkRoleId : null;

    private async Task<IDisplayResult> EditorAsync(string roleId)
    {
        var roles = await _workRoles.ListAsync(activeOnly: false);
        var options = roles
            .Where(role => role.Active || role.ItemId == roleId)
            .Select(role => new SelectListItem(role.Active ? role.Name : S["{0} (off)", role.Name].Value, role.ItemId))
            .ToList();

        return Initialize<StaffWorkRoleViewModel>("StaffWorkRole_Edit", model =>
        {
            model.DefaultWorkRoleId = roleId;
            model.WorkRoles = options;
        }).Location(l => l.Zone("Content", "5").Card(_ratesSource, "40"));
    }

    private async Task<bool> CanManageAsync()
        => await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, RatesPermissions.ManageRates);
}
