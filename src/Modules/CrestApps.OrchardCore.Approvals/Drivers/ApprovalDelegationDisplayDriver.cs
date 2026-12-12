using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Approvals.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Approvals.Drivers;

/// <summary>
/// The admin row and editor of an approval delegation.
/// </summary>
public sealed class ApprovalDelegationDisplayDriver : DisplayDriver<ApprovalDelegation>
{
    private readonly IApprovalTypeCatalog _types;
    private readonly UserManager<IUser> _userManager;
    private readonly ILocalClock _localClock;
    private readonly IStringLocalizerFactory _localizerFactory;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalDelegationDisplayDriver"/> class.
    /// </summary>
    public ApprovalDelegationDisplayDriver(
        IApprovalTypeCatalog types,
        UserManager<IUser> userManager,
        ILocalClock localClock,
        IStringLocalizerFactory localizerFactory,
        IStringLocalizer<ApprovalDelegationDisplayDriver> stringLocalizer)
    {
        _types = types;
        _userManager = userManager;
        _localClock = localClock;
        _localizerFactory = localizerFactory;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task<IDisplayResult> DisplayAsync(ApprovalDelegation delegation, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{delegation.DelegatorName} {delegation.DelegateName}".ToLowerInvariant();
        }

        return CombineAsync(
            View("ApprovalDelegation_Fields_SummaryAdmin", delegation)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ApprovalDelegation_Tags_SummaryAdmin", delegation)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("ApprovalDelegation_Buttons_SummaryAdmin", delegation).Location("Actions:5"),
            View("ApprovalDelegation_ActionsMenu_SummaryAdmin", delegation).Location("ActionsMenu:10"));
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(ApprovalDelegation delegation, BuildEditorContext context)
        => Initialize<ApprovalDelegationViewModel>("ApprovalDelegationFields_Edit", async model =>
        {
            var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

            model.DelegatorUserId = delegation.DelegatorUserId;
            model.DelegateUserId = delegation.DelegateUserId;
            model.StartsOn = delegation.StartsOn == default ? today : delegation.StartsOn;
            model.EndsOn = delegation.EndsOn == default ? today.AddDays(7) : delegation.EndsOn;
            model.Types = [.. delegation.Types ?? []];
            model.Note = delegation.Note;
            model.TypeOptions = [.. _types.List().Select(type => new SelectListItem(
                type.DisplayName is null ? type.Name : _localizerFactory.Localize(type.DisplayName).Value,
                type.Name,
                model.Types.Contains(type.Name, StringComparer.OrdinalIgnoreCase)))];
        }).Location(l => l.Zone("Content", "1").Card(S["The Delegation"], "10"));

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(ApprovalDelegation delegation, UpdateEditorContext context)
    {
        var model = new ApprovalDelegationViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        delegation.DelegatorUserId = Clean(model.DelegatorUserId);
        delegation.DelegateUserId = Clean(model.DelegateUserId);
        delegation.StartsOn = model.StartsOn ?? default;
        delegation.EndsOn = model.EndsOn ?? default;
        delegation.Types = [.. (model.Types ?? []).Where(type => _types.Find(type) is not null).Distinct(StringComparer.OrdinalIgnoreCase)];
        delegation.Note = Clean(model.Note);
        delegation.DelegatorName = await NameOfAsync(delegation.DelegatorUserId);
        delegation.DelegateName = await NameOfAsync(delegation.DelegateUserId);

        if (delegation.DelegatorUserId is not null && delegation.DelegatorName is null)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.DelegatorUserId), S["The person whose approvals are handed over doesn't exist."]);
        }

        if (delegation.DelegateUserId is not null && delegation.DelegateName is null)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.DelegateUserId), S["The person who decides in their place doesn't exist."]);
        }

        return Edit(delegation, context);
    }

    private async Task<string> NameOfAsync(string userId)
        => string.IsNullOrEmpty(userId) ? null : (await _userManager.FindByIdAsync(userId))?.UserName;

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
