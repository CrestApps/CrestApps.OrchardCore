using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Tickets.Changes.Calendar;
using CrestApps.OrchardCore.Tickets.Changes.Indexes;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Changes.ViewModels;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Changes.Controllers;

/// <summary>
/// The change pages under Service Desk: the change list, the standard change templates, the change calendar, and the
/// moves a person makes from a change's panel.
/// </summary>
public sealed class ChangesController : Controller
{
    private readonly ChangeService _changes;
    private readonly ITicketService _tickets;
    private readonly ITicketAccessService _access;
    private readonly IAuthorizationService _authorizationService;
    private readonly ISession _session;
    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitions;
    private readonly INotifier _notifier;
    private readonly IStringLocalizer<ChangeNames> _names;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangesController"/> class.
    /// </summary>
    public ChangesController(
        ChangeService changes,
        ITicketService tickets,
        ITicketAccessService access,
        IAuthorizationService authorizationService,
        ISession session,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitions,
        INotifier notifier,
        IStringLocalizer<ChangeNames> names,
        IHtmlLocalizer<ChangesController> htmlLocalizer,
        IStringLocalizer<ChangesController> stringLocalizer)
    {
        _changes = changes;
        _tickets = tickets;
        _access = access;
        _authorizationService = authorizationService;
        _session = session;
        _contentManager = contentManager;
        _contentDefinitions = contentDefinitions;
        _notifier = notifier;
        _names = names;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the changes the person may view, by state and type.
    /// </summary>
    /// <param name="form">The search and filters.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <returns>The page.</returns>
    [Admin("tickets/changes", "TicketChanges")]
    public Task<IActionResult> Index(ChangesListViewModel form, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
        => ListAsync(form, templates: false, pagerParameters, pagerOptions.Value, shapeFactory);

    /// <summary>
    /// Lists the standard change templates, which standard changes are made from.
    /// </summary>
    /// <param name="form">The search.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <returns>The page.</returns>
    [Admin("tickets/changes/templates", "TicketChangeTemplates")]
    public Task<IActionResult> Templates(ChangesListViewModel form, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
        => ListAsync(form, templates: true, pagerParameters, pagerOptions.Value, shapeFactory);

    /// <summary>
    /// Opens the change calendar.
    /// </summary>
    /// <returns>The calendar page.</returns>
    [Admin("tickets/changes/calendar", "TicketChangeCalendar")]
    public async Task<IActionResult> Calendar()
    {
        if (!await _authorizationService.AuthorizeAsync(User, TicketsChangesPermissions.ViewChanges))
        {
            return Forbid();
        }

        if (HttpContext.RequestServices.GetService<ChangeCalendar>() is not { } changeCalendar
            || await changeCalendar.GetCalendarAsync(HttpContext.RequestAborted) is not { } calendar)
        {
            await _notifier.WarningAsync(H["Turn on 'Calendars' to see the change calendar."]);

            return RedirectToAction(nameof(Index));
        }

        return RedirectToAction("Index", "Calendar", new { area = CalendarsConstants.Features.Calendars, calendars = calendar.ItemId });
    }

    /// <summary>
    /// Moves a change: submits, schedules, starts, completes, backs out, reviews or closes it.
    /// </summary>
    /// <param name="id">The change's ticket.</param>
    /// <param name="move">The state it moves to.</param>
    /// <returns>The ticket page.</returns>
    [HttpPost]
    [Admin("ticket/{id}/change/move", "TicketChangeMove")]
    public async Task<IActionResult> Move(string id, ChangeState move)
    {
        if (await _tickets.GetAsync(id) is not { } ticket)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, TicketsChangesPermissions.ManageChanges)
            || !await _access.CanAsync(User, ticket, TicketOperation.Edit, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        var result = await _changes.MoveAsync(id, move, User, HttpContext.RequestAborted);

        await NotifyAsync(result, H["The change is now {0}.", move]);

        return RedirectToAction("Display", "Tickets", new { area = TicketsConstants.Features.Tickets, id });
    }

    /// <summary>
    /// Makes a standard change from a template.
    /// </summary>
    /// <param name="id">The template's ticket.</param>
    /// <returns>The new change's page.</returns>
    [HttpPost]
    [Admin("tickets/changes/templates/{id}/use", "TicketChangeTemplateUse")]
    public async Task<IActionResult> UseTemplate(string id)
    {
        if (await _tickets.GetAsync(id) is not { } template)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, TicketsChangesPermissions.ManageChanges)
            || !await _access.CanAsync(User, template, TicketOperation.ViewAssigned, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        var result = await _changes.CreateFromTemplateAsync(id, User, HttpContext.RequestAborted);

        await NotifyAsync(result, H["A standard change was made from the template. Set its window and submit it."]);

        return result.Succeeded
            ? RedirectToAction("Display", "Tickets", new { area = TicketsConstants.Features.Tickets, id = result.Ticket.ContentItemId })
            : RedirectToAction(nameof(Templates));
    }

    /// <summary>
    /// Makes a standard change template of an approved change.
    /// </summary>
    /// <param name="id">The change's ticket.</param>
    /// <returns>The template's page.</returns>
    [HttpPost]
    [Admin("ticket/{id}/change/template", "TicketChangeMakeTemplate")]
    public async Task<IActionResult> MakeTemplate(string id)
    {
        if (await _tickets.GetAsync(id) is not { } ticket)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, TicketsChangesPermissions.ManageChanges)
            || !await _access.CanAsync(User, ticket, TicketOperation.ViewAssigned, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        var result = await _changes.CreateTemplateAsync(id, User, HttpContext.RequestAborted);

        await NotifyAsync(result, H["A standard change template was made from the approved change."]);

        return RedirectToAction("Display", "Tickets", new { area = TicketsConstants.Features.Tickets, id = result.Succeeded ? result.Ticket.ContentItemId : id });
    }

    private async Task<IActionResult> ListAsync(ChangesListViewModel form, bool templates, PagerParameters pagerParameters, PagerOptions pagerOptions, IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, TicketsChangesPermissions.ViewChanges))
        {
            return Forbid();
        }

        var cancellationToken = HttpContext.RequestAborted;
        var desks = (await _access.GetViewScopesAsync(User, cancellationToken)).Keys.ToArray();
        var pager = new Pager(pagerParameters, pagerOptions);
        var rows = new List<ChangeRow>();
        var count = 0;

        if (desks.Length > 0)
        {
            var query = _session.Query<ContentItem, ChangeIndex>(index => index.DeskId.IsIn(desks) && index.IsTemplate == templates);

            if (!string.IsNullOrWhiteSpace(form.Q))
            {
                var search = form.Q.Trim();

                query = query.Where(index => index.Number.Contains(search));
            }

            if (Enum.TryParse<ChangeState>(form.State, out var state))
            {
                var value = state.ToString();

                query = query.Where(index => index.State == value);
            }

            if (Enum.TryParse<ChangeType>(form.Type, out var type))
            {
                var value = type.ToString();

                query = query.Where(index => index.ChangeType == value);
            }

            count = await query.CountAsync(cancellationToken);

            var canManage = await _authorizationService.AuthorizeAsync(User, TicketsChangesPermissions.ManageChanges);

            foreach (var item in await query.OrderByDescending(index => index.PlannedStartUtc).ThenByDescending(index => index.Id).Skip(pager.GetStartIndex()).Take(pager.PageSize).ListAsync(cancellationToken))
            {
                // A desk the person sees only part of (their team's or their own tickets) is checked ticket by ticket.
                if (await _access.CanAsync(User, item, TicketOperation.ViewAssigned, cancellationToken))
                {
                    rows.Add(new ChangeRow
                    {
                        Ticket = item,
                        Change = item.GetOrCreate<ChangePart>(),
                        Part = item.GetOrCreate<TicketPart>(),
                        IsTemplateList = templates,
                        CanManage = canManage,
                    });
                }
            }
        }

        form.Templates = templates;
        form.ChangeTypes = [.. (await _contentDefinitions.ListTypeDefinitionsAsync())
            .Where(type => type.Parts.Any(part => part.PartDefinition.Name == TicketsCmdbConstants.Changes.PartName))
            .Select(type => new SelectListItem(type.DisplayName, type.Name))];
        form.List = new AdminListContext<ChangeRow>
        {
            Source = rows,
            ToolbarActions = templates ? null : await CreateFiltersAsync(form, shapeFactory),
            Pager = await shapeFactory.PagerAsync(pager, count),
        };

        return View(nameof(Index), form);
    }

    // The parameters keep their lowercase names in the address.
    private ValueTask<IShape> CreateFiltersAsync(ChangesListViewModel form, IShapeFactory shapeFactory)
        => shapeFactory.CreateAdminListFiltersAsync(
            "Changes",
            "changes-filter",
            new AdminListFilter("state",
            [
                new SelectListItem(S["Every state"], string.Empty),
                .. Enum.GetValues<ChangeState>().Select(state => new SelectListItem(ChangeNames.Of(_names, state), state.ToString(), form.State == state.ToString())),
            ], S["State"], S["State"]),
            new AdminListFilter("type",
            [
                new SelectListItem(S["Every type"], string.Empty),
                .. Enum.GetValues<ChangeType>().Select(type => new SelectListItem(ChangeNames.Of(_names, type), type.ToString(), form.Type == type.ToString())),
            ], S["Type"], S["Type"]));

    private async Task NotifyAsync(ChangeResult result, LocalizedHtmlString success)
    {
        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(success);

            return;
        }

        foreach (var error in result.Errors)
        {
            await _notifier.ErrorAsync(H["{0}", error]);
        }
    }
}
