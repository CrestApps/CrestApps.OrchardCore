using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Tickets.Email.Models;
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

namespace CrestApps.OrchardCore.Tickets.Email.Controllers;

/// <summary>
/// The admin pages of the e-mail addresses mapped to desks, under Service Desk beside the desks.
/// </summary>
[Admin]
public sealed class TicketEmailAddressesController : CatalogAdminController<TicketEmailAddress>
{
    private const string IndexRoute = "tickets/email-addresses";
    private const string IndexRouteName = "TicketEmailAddressesIndex";

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailAddressesController"/> class.
    /// </summary>
    public TicketEmailAddressesController(
        ICatalogManager<TicketEmailAddress> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<TicketEmailAddress> displayManager,
        INotifier notifier,
        IHtmlLocalizer<TicketEmailAddressesController> htmlLocalizer,
        IStringLocalizer<TicketEmailAddressesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => TicketsPermissions.ManageTicketSettings;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["E-mail address"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New e-mail address"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The e-mail address is mapped to its desk. Mail sent to it now opens and continues tickets."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The e-mail address has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The e-mail address is no longer mapped. Mail sent to it reaches the messaging workspace again."];

    /// <inheritdoc/>
    protected override void SetName(TicketEmailAddress entry, string name)
        => entry.Name = name;

    /// <summary>
    /// Lists the records.
    /// </summary>
    /// <param name="options">The list options.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <returns>The list page.</returns>
    [Admin(IndexRoute, IndexRouteName)]
    public Task<IActionResult> Index(
        CatalogEntryOptions options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
        => IndexAsync(options, pagerParameters, pagerOptions, shapeFactory);

    /// <summary>
    /// Applies the list's search.
    /// </summary>
    /// <param name="model">The list.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin(IndexRoute, IndexRouteName)]
    public Task<IActionResult> IndexFilterPost(ListCatalogEntryViewModel model, PagerParameters pagerParameters)
        => IndexFilterPostAsync(model, pagerParameters);

    /// <summary>
    /// Shows the editor of a new record.
    /// </summary>
    /// <param name="cloneId">The record to copy, if any.</param>
    /// <returns>The editor.</returns>
    [Admin("tickets/email-addresses/create", "TicketEmailAddressesCreate")]
    public Task<IActionResult> Create(string cloneId = null)
        => CreateAsync(cloneId);

    /// <summary>
    /// Creates a record.
    /// </summary>
    /// <param name="cloneId">The record copied, if any.</param>
    /// <returns>A redirect to the list, or the editor with its errors.</returns>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("tickets/email-addresses/create", "TicketEmailAddressesCreate")]
    public Task<IActionResult> CreatePost(string cloneId = null)
        => CreatePostAsync(cloneId);

    /// <summary>
    /// Shows the editor of a record.
    /// </summary>
    /// <param name="id">The record.</param>
    /// <returns>The editor.</returns>
    [Admin("tickets/email-addresses/edit/{id}", "TicketEmailAddressesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    /// <summary>
    /// Saves a record.
    /// </summary>
    /// <param name="id">The record.</param>
    /// <returns>A redirect to the list, or the editor with its errors.</returns>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("tickets/email-addresses/edit/{id}", "TicketEmailAddressesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    /// <summary>
    /// Deletes a record.
    /// </summary>
    /// <param name="id">The record.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [Admin("tickets/email-addresses/delete/{id}", "TicketEmailAddressesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
