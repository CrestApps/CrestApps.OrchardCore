using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// The admin pages of recurring ticket schedules (Service Desk &gt; Recurring Tickets).
/// </summary>
[Admin]
[Feature(TicketsConstants.Features.Recurring)]
public sealed class RecurringTicketSchedulesController : CatalogAdminController<RecurringTicketSchedule>
{
    private const string IndexRoute = "tickets/recurring";
    private const string IndexRouteName = "RecurringTicketSchedulesIndex";

    public RecurringTicketSchedulesController(
        ICatalogManager<RecurringTicketSchedule> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<RecurringTicketSchedule> displayManager,
        INotifier notifier,
        IHtmlLocalizer<RecurringTicketSchedulesController> htmlLocalizer,
        IStringLocalizer<RecurringTicketSchedulesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => TicketsPermissions.ManageRecurringTickets;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["Recurring ticket"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New recurring ticket"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The recurring ticket has been created."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The recurring ticket has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The recurring ticket has been deleted."];

    /// <inheritdoc/>
    protected override void SetName(RecurringTicketSchedule entry, string name)
        => entry.Name = name;

    /// <inheritdoc/>
    protected override void InitializeClone(RecurringTicketSchedule clone, RecurringTicketSchedule source)
    {
        // A copy starts afresh: it handled no occurrence and is off until it is reviewed.
        clone.Enabled = false;
        clone.LastOccurrence = null;
        clone.LastTicketId = null;
        clone.OccurrenceCount = 0;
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

    [Admin("tickets/recurring/create", "RecurringTicketSchedulesCreate")]
    public Task<IActionResult> Create(string cloneId = null)
        => CreateAsync(cloneId);

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("tickets/recurring/create", "RecurringTicketSchedulesCreate")]
    public Task<IActionResult> CreatePost(string cloneId = null)
        => CreatePostAsync(cloneId);

    [Admin("tickets/recurring/edit/{id}", "RecurringTicketSchedulesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("tickets/recurring/edit/{id}", "RecurringTicketSchedulesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("tickets/recurring/clone/{id}", "RecurringTicketSchedulesClone")]
    public Task<IActionResult> Clone(string id)
        => ClonePostAsync(id);

    [HttpPost]
    [Admin("tickets/recurring/delete/{id}", "RecurringTicketSchedulesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);

    /// <summary>
    /// Opens the tickets of the schedule's occurrences that are due now, as the background task would.
    /// </summary>
    /// <param name="id">The schedule.</param>
    /// <param name="recurring">The recurring ticket service.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [Admin("tickets/recurring/run/{id}", "RecurringTicketSchedulesRun")]
    public async Task<IActionResult> Run(string id, [FromServices] IRecurringTicketService recurring)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        var occurrences = await recurring.RunAsync(id, HttpContext.RequestAborted);

        if (occurrences.Count == 0)
        {
            await Notifier.InformationAsync(H["No occurrence of this schedule is due yet."]);
        }
        else
        {
            await Notifier.SuccessAsync(H["Occurrences handled: {0}. Tickets opened: {1}.", occurrences.Count, occurrences.Count(occurrence => occurrence.TicketId is not null)]);
        }

        return RedirectToAction(nameof(Index));
    }
}
