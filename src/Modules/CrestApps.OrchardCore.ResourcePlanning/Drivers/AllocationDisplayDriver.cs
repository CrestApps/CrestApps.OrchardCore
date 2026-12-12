using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.ResourcePlanning.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ResourcePlanning.Drivers;

/// <summary>
/// Shows an allocation in the list (List and Grid layouts), with its work masked as busy where the viewer may not see
/// it, and its editor in three cards: the work, the person or work role, and the hours.
/// </summary>
internal sealed class AllocationDisplayDriver : DisplayDriver<Allocation>
{
    private const int WorkItemChoices = 100;

    private readonly ResourcePlanningLabels _labels;
    private readonly AllocationEditorState _state;
    private readonly IWorkItemDirectory _workItems;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    public AllocationDisplayDriver(
        ResourcePlanningLabels labels,
        AllocationEditorState state,
        IWorkItemDirectory workItems,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<AllocationDisplayDriver> stringLocalizer)
    {
        _labels = labels;
        _state = state;
        _workItems = workItems;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> DisplayAsync(Allocation allocation, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        await _labels.LoadAsync([allocation], _httpContextAccessor.HttpContext?.User);

        var row = new AllocationRowViewModel(
            allocation,
            _labels.PersonName(allocation.StaffMemberId),
            await _labels.RoleNameAsync(allocation.WorkRoleId),
            _labels.WorkItem(allocation.WorkItem));

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{row.PersonName} {row.RoleName} {row.WorkItem?.Title}".ToLowerInvariant();
        }

        return Combine(
            View("Allocation_Fields_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("Allocation_Work_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Work:5"),
            View("Allocation_Tags_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Hours:5"),
            View("Allocation_Meta_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Dates:5"),
            View("Allocation_Buttons_SummaryAdmin", row).Location("Actions:5"),
            View("Allocation_ActionsMenu_SummaryAdmin", row).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(Allocation allocation, BuildEditorContext context)
        => Combine(
            Initialize<AllocationWorkViewModel>("AllocationWork_Edit", async model =>
            {
                var viewer = _httpContextAccessor.HttpContext?.User;

                model.WorkItem = allocation.WorkItem.IsEmpty ? null : allocation.WorkItem.ToString();
                model.Notes = allocation.Notes;

                var choices = (await _workItems.SearchAsync(null, null, viewer, WorkItemChoices)).ToList();

                if (!allocation.WorkItem.IsEmpty && choices.All(item => item.Item != allocation.WorkItem)
                    && (await _workItems.GetAsync([allocation.WorkItem], viewer)).TryGetValue(allocation.WorkItem, out var current))
                {
                    choices.Insert(0, current);
                }

                model.WorkItems = [.. choices.Select(item => new SelectListItem(
                    item.CanView ? $"{item.Number} {item.Title}".Trim() : S["Busy"].Value,
                    item.Item.ToString(),
                    item.Item == allocation.WorkItem))];
            }).Location(l => l.Zone("Content", "1").Card(S["Work"], "10")),
            Initialize<AllocationPersonViewModel>("AllocationPerson_Edit", async model =>
            {
                model.StaffMemberId = allocation.StaffMemberId;
                model.WorkRoleId = allocation.WorkRoleId;
                model.AssignWorkItem = _state.AssignWorkItem;
                model.WorkRoles = [.. (await _labels.RolesAsync())
                    .OrderBy(role => role.Value, StringComparer.CurrentCultureIgnoreCase)
                    .Select(role => new SelectListItem(role.Value, role.Key, role.Key == allocation.WorkRoleId))];
            }).Location(l => l.Zone("Content", "1").Card(S["Person or Role"], "20")),
            Initialize<AllocationHoursViewModel>("AllocationHours_Edit", async model =>
            {
                model.StartDate = allocation.StartDate == default ? null : allocation.StartDate;
                model.EndDate = allocation.EndDate == default ? null : allocation.EndDate;
                model.ByDay = !allocation.TotalMinutes.HasValue;
                model.HoursPerDay = CapacityProfileDisplayDriver.Hours(allocation.MinutesPerDay);
                model.TotalHours = CapacityProfileDisplayDriver.Hours(allocation.TotalMinutes);
                model.Kind = allocation.Kind;
                model.OverrideReason = allocation.OverrideReason;
                model.CanOverride = await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ResourcePlanningPermissions.OverrideOverallocation);
            }).Location(l => l.Zone("Content", "1").Card(S["Hours"], "30")));

    public override async Task<IDisplayResult> UpdateAsync(Allocation allocation, UpdateEditorContext context)
    {
        var work = new AllocationWorkViewModel();
        var person = new AllocationPersonViewModel();
        var hours = new AllocationHoursViewModel();

        await context.Updater.TryUpdateModelAsync(work, Prefix);
        await context.Updater.TryUpdateModelAsync(person, Prefix);
        await context.Updater.TryUpdateModelAsync(hours, Prefix);

        allocation.WorkItem = RecordRef.TryParse(work.WorkItem, out var item) ? item : default;
        allocation.Notes = work.Notes;
        allocation.StaffMemberId = string.IsNullOrWhiteSpace(person.StaffMemberId) ? null : person.StaffMemberId;
        allocation.WorkRoleId = string.IsNullOrWhiteSpace(person.WorkRoleId) ? null : person.WorkRoleId;
        _state.AssignWorkItem = person.AssignWorkItem;

        if (hours.StartDate is null)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(hours.StartDate), S["Choose the first day."]);
        }

        if (hours.EndDate is null)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(hours.EndDate), S["Choose the last day."]);
        }

        allocation.StartDate = hours.StartDate ?? default;
        allocation.EndDate = hours.EndDate ?? hours.StartDate ?? default;
        allocation.MinutesPerDay = hours.ByDay ? CapacityProfileDisplayDriver.Minutes(hours.HoursPerDay) : null;
        allocation.TotalMinutes = hours.ByDay ? null : CapacityProfileDisplayDriver.Minutes(hours.TotalHours);
        allocation.Kind = hours.Kind;
        allocation.OverrideReason = hours.OverrideReason;

        return Edit(allocation, context);
    }
}
