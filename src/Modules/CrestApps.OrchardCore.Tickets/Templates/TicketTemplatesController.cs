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
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// The admin pages of ticket templates (Service Desk &gt; Templates), and the page agents choose a template on to open a
/// ticket from it.
/// </summary>
[Admin]
[Feature(TicketsConstants.Features.Templates)]
public sealed class TicketTemplatesController : CatalogAdminController<TicketTemplate>
{
    private const string IndexRoute = "tickets/templates";
    private const string IndexRouteName = "TicketTemplatesIndex";

    public TicketTemplatesController(
        ICatalogManager<TicketTemplate> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<TicketTemplate> displayManager,
        INotifier notifier,
        IHtmlLocalizer<TicketTemplatesController> htmlLocalizer,
        IStringLocalizer<TicketTemplatesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => TicketsPermissions.ManageTicketTemplates;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["Ticket template"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New ticket template"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The ticket template has been created."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The ticket template has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The ticket template has been deleted."];

    /// <inheritdoc/>
    protected override void SetName(TicketTemplate entry, string name)
        => entry.Name = name;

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

    [Admin("tickets/templates/create", "TicketTemplatesCreate")]
    public Task<IActionResult> Create(string cloneId = null)
        => CreateAsync(cloneId);

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("tickets/templates/create", "TicketTemplatesCreate")]
    public Task<IActionResult> CreatePost(string cloneId = null)
        => CreatePostAsync(cloneId);

    [Admin("tickets/templates/edit/{id}", "TicketTemplatesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("tickets/templates/edit/{id}", "TicketTemplatesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("tickets/templates/clone/{id}", "TicketTemplatesClone")]
    public Task<IActionResult> Clone(string id)
        => ClonePostAsync(id);

    [HttpPost]
    [Admin("tickets/templates/delete/{id}", "TicketTemplatesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);

    /// <summary>
    /// Lists the templates an agent may open a ticket from: those of the ticket types a desk the agent creates tickets on
    /// takes. Choosing one opens the New Ticket page filled from it.
    /// </summary>
    /// <param name="templates">The template service.</param>
    /// <param name="desks">The desks.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <returns>The page.</returns>
    [Admin("tickets/new-from-template", "TicketTemplatesChoose")]
    public async Task<IActionResult> Choose(
        [FromServices] ITicketTemplateService templates,
        [FromServices] ICatalog<TicketDesk> desks,
        [FromServices] IContentDefinitionManager contentDefinitionManager)
    {
        var cancellationToken = HttpContext.RequestAborted;
        var usable = new List<TicketDesk>();

        // Opening a ticket for someone is replying on a desk, as on the New Ticket page.
        foreach (var desk in await desks.GetAllAsync(cancellationToken))
        {
            if (await AuthorizationService.AuthorizeAsync(User, TicketsPermissions.ForDesk(TicketOperation.Reply, desk)))
            {
                usable.Add(desk);
            }
        }

        if (usable.Count == 0)
        {
            return Forbid();
        }

        var typeNames = (await contentDefinitionManager.ListTypeDefinitionsAsync()).ToDictionary(type => type.Name, type => type.DisplayName, StringComparer.OrdinalIgnoreCase);
        var model = new TicketTemplateChoiceViewModel
        {
            Templates = [.. (await templates.ListAsync(cancellationToken: cancellationToken))
                .Where(template => usable.Any(desk => desk.TicketTypes.Count == 0 || desk.TicketTypes.Contains(template.TicketType, StringComparer.OrdinalIgnoreCase)))
                .Select(template => new TicketTemplateChoice(template.ItemId, template.Name, template.Description, typeNames.GetValueOrDefault(template.TicketType ?? string.Empty) ?? template.TicketType, template.TicketType))],
            CanManage = await AuthorizationService.AuthorizeAsync(User, TicketsPermissions.ManageTicketTemplates),
        };

        return View(model);
    }
}

/// <summary>
/// The templates an agent may open a ticket from.
/// </summary>
public class TicketTemplateChoiceViewModel
{
    public IReadOnlyList<TicketTemplateChoice> Templates { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the user may add ticket templates, so the page offers to when there are none.
    /// </summary>
    public bool CanManage { get; set; }
}

/// <summary>
/// A template an agent may open a ticket from.
/// </summary>
/// <param name="Id">The template's id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Description">What it is for.</param>
/// <param name="TypeName">The name of its ticket type.</param>
/// <param name="ContentType">Its ticket type.</param>
public sealed record TicketTemplateChoice(string Id, string Name, string Description, string TypeName, string ContentType);
