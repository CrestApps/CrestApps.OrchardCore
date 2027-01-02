using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// The admin pages of escalation chains (Service Desk &gt; Escalations).
/// </summary>
[Admin]
public sealed class TicketEscalationChainsController : CatalogAdminController<TicketEscalationChain>
{
    private const string IndexRoute = "tickets/escalations";
    private const string IndexRouteName = "TicketEscalationChainsIndex";

    public TicketEscalationChainsController(
        ICatalogManager<TicketEscalationChain> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<TicketEscalationChain> displayManager,
        INotifier notifier,
        IHtmlLocalizer<TicketEscalationChainsController> htmlLocalizer,
        IStringLocalizer<TicketEscalationChainsController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => TicketsPermissions.ManageEscalations;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["Escalation chain"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New escalation chain"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The escalation chain has been created."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The escalation chain has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The escalation chain has been deleted."];

    /// <inheritdoc/>
    protected override void SetName(TicketEscalationChain entry, string name)
        => entry.Name = name;

    /// <inheritdoc/>
    protected override void InitializeClone(TicketEscalationChain clone, TicketEscalationChain source)
    {
        // A desk has one chain: the copy is off and names no desk until it is reviewed.
        clone.Enabled = false;
        clone.DeskId = null;

        foreach (var step in clone.Steps ?? [])
        {
            step.Id = null;
        }
    }

    [Admin(IndexRoute, IndexRouteName)]
    public Task<IActionResult> Index(
        CatalogEntryOptions options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
        => IndexAsync(options, pagerParameters, pagerOptions, shapeFactory);

    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin(IndexRoute, IndexRouteName)]
    public Task<IActionResult> IndexFilterPost(ListCatalogEntryViewModel model, PagerParameters pagerParameters)
        => IndexFilterPostAsync(model, pagerParameters);

    [Admin("tickets/escalations/create", "TicketEscalationChainsCreate")]
    public Task<IActionResult> Create(string cloneId = null)
        => CreateAsync(cloneId);

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("tickets/escalations/create", "TicketEscalationChainsCreate")]
    public Task<IActionResult> CreatePost(string cloneId = null)
        => CreatePostAsync(cloneId);

    [Admin("tickets/escalations/edit/{id}", "TicketEscalationChainsEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("tickets/escalations/edit/{id}", "TicketEscalationChainsEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("tickets/escalations/clone/{id}", "TicketEscalationChainsClone")]
    public Task<IActionResult> Clone(string id)
        => ClonePostAsync(id);

    [HttpPost]
    [Admin("tickets/escalations/delete/{id}", "TicketEscalationChainsDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
