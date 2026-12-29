using System.Security.Claims;
using CrestApps.OrchardCore.Projects.Core;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Projects.Drivers;

/// <summary>
/// Shows a change order in the project's list (List and Grid layouts), and its editor. The amount is shown and edited
/// only by people who may see the project's money, and the row offers a decision only to who may take it now.
/// </summary>
internal sealed class ChangeOrderDisplayDriver : DisplayDriver<ChangeOrder>
{
    private static readonly LocalizationSource _changeOrderSource = LocalizationSource.Create<ChangeOrderDisplayDriver>("Change order");

    private readonly ProjectStore _projects;
    private readonly IProjectAccessService _access;
    private readonly IChangeOrderService _changeOrders;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public ChangeOrderDisplayDriver(
        ProjectStore projects,
        IProjectAccessService access,
        IChangeOrderService changeOrders,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<ChangeOrderDisplayDriver> stringLocalizer)
    {
        _projects = projects;
        _access = access;
        _changeOrders = changeOrders;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> DisplayAsync(ChangeOrder changeOrder, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        var financials = await CanViewFinancialsAsync(changeOrder.ProjectId);
        var approver = changeOrder.Status == ChangeOrderStatus.Submitted
            && _httpContextAccessor.HttpContext?.User is { } user
            && await _authorizationService.AuthorizeAsync(user, ProjectsPermissions.ApproveChangeOrders)
                ? user
                : null;
        var blocker = approver is null
            ? null
            : await _changeOrders.GetDecisionBlockerAsync(changeOrder, approver.FindFirstValue(ClaimTypes.NameIdentifier));
        var canDecide = approver is not null && blocker is null;
        var canSubmit = changeOrder.Status == ChangeOrderStatus.Draft
            && await _projects.FindByIdAsync(changeOrder.ProjectId) is { } project
            && ProjectLifecycle.IsOpen(project.Status);

        return Combine(
            Initialize<ChangeOrderSummaryViewModel>("ChangeOrder_Fields_SummaryAdmin", model =>
            {
                model.ChangeOrder = changeOrder;
                model.DecisionBlocker = blocker;
            })
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ChangeOrder_Status_SummaryAdmin", changeOrder)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:5"),
            Initialize<ChangeOrderSummaryViewModel>("ChangeOrder_Delta_SummaryAdmin", model =>
            {
                model.ChangeOrder = changeOrder;
                model.ShowAmount = financials;
            })
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Change:5"),
            View("ChangeOrder_Buttons_SummaryAdmin", changeOrder).Location("Actions:5"),
            Initialize<ChangeOrderSummaryViewModel>("ChangeOrder_ActionsMenu_SummaryAdmin", model =>
            {
                model.ChangeOrder = changeOrder;
                model.CanDecide = canDecide;
                model.CanSubmit = canSubmit;
            })
                .Location("ActionsMenu:10")
                // Without an action there is no menu to open.
                .RenderWhen(() => Task.FromResult(canDecide || changeOrder.Status == ChangeOrderStatus.Draft)));
    }

    public override IDisplayResult Edit(ChangeOrder changeOrder, BuildEditorContext context)
        => Initialize<ChangeOrderViewModel>("ChangeOrderFields_Edit", async model =>
        {
            var project = await _projects.FindByIdAsync(changeOrder.ProjectId);

            model.Number = changeOrder.Number;
            model.Title = changeOrder.Title;
            model.Description = changeOrder.Description;
            model.PhaseId = changeOrder.PhaseId;
            model.Category = changeOrder.Category;
            model.EffortHours = Math.Round(changeOrder.EffortDeltaMinutes / 60m, 2);
            model.AmountDelta = changeOrder.AmountDelta;
            model.Currency = project?.Currency;
            model.ShowAmount = await CanViewFinancialsAsync(changeOrder.ProjectId);
            model.Phases = [.. (project?.Phases ?? []).OrderBy(phase => phase.Order).Select(phase => new SelectListItem(phase.Name, phase.Id, phase.Id == changeOrder.PhaseId))];
        }).Location(l => l.Zone("Content", "1").Card(_changeOrderSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(ChangeOrder changeOrder, UpdateEditorContext context)
    {
        var model = new ChangeOrderViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        changeOrder.Title = model.Title;
        changeOrder.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        changeOrder.PhaseId = string.IsNullOrEmpty(model.PhaseId) ? null : model.PhaseId;
        changeOrder.Category = model.Category;
        changeOrder.SetFigures(
            (int)Math.Round(model.EffortHours * 60m, MidpointRounding.AwayFromZero),
            await CanViewFinancialsAsync(changeOrder.ProjectId) ? model.AmountDelta : changeOrder.AmountDelta,
            _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier));

        return Edit(changeOrder, context);
    }

    private async Task<bool> CanViewFinancialsAsync(string projectId)
        => _httpContextAccessor.HttpContext?.User is { } user
            && await _projects.FindByIdAsync(projectId) is { } project
            && await _access.CanViewFinancialsAsync(user, project);
}

/// <summary>
/// The editor of a change order.
/// </summary>
public class ChangeOrderViewModel
{
    /// <summary>Gets or sets the number, shown once given.</summary>
    [BindNever]
    public string Number { get; set; }

    /// <summary>Gets or sets the title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets what changes and why.</summary>
    public string Description { get; set; }

    /// <summary>Gets or sets the phase.</summary>
    public string PhaseId { get; set; }

    /// <summary>Gets or sets the budget category.</summary>
    public ProjectCostCategory Category { get; set; }

    /// <summary>Gets or sets the effort the change adds, in hours.</summary>
    public decimal EffortHours { get; set; }

    /// <summary>Gets or sets the amount the change adds to the budget.</summary>
    public decimal AmountDelta { get; set; }

    /// <summary>Gets or sets the project's currency.</summary>
    [BindNever]
    public string Currency { get; set; }

    /// <summary>Gets or sets whether the amount is shown.</summary>
    [BindNever]
    public bool ShowAmount { get; set; }

    /// <summary>Gets or sets the phases to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Phases { get; set; } = [];
}

/// <summary>
/// A change order's row of the list.
/// </summary>
public class ChangeOrderSummaryViewModel
{
    /// <summary>Gets or sets the change order.</summary>
    public ChangeOrder ChangeOrder { get; set; }

    /// <summary>Gets or sets whether its amount is shown.</summary>
    public bool ShowAmount { get; set; }

    /// <summary>Gets or sets why the viewer can't decide it now, or <see langword="null"/>.</summary>
    public string DecisionBlocker { get; set; }

    /// <summary>Gets or sets whether the viewer may approve or reject it now.</summary>
    public bool CanDecide { get; set; }

    /// <summary>Gets or sets whether it is a draft that can be submitted: its project is neither closed nor cancelled.</summary>
    public bool CanSubmit { get; set; }
}
