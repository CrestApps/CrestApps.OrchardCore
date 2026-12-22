using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Waivers.Controllers;

/// <summary>
/// The admin pages of waiver documents: the list and the editor, which other modules extend with their own settings.
/// </summary>
[Admin]
public sealed class WaiversController : CatalogAdminController<WaiverDocument>
{
    private const string IndexRoute = "waivers";
    private const string IndexRouteName = "WaiversIndex";

    private readonly WaiverSignatureStore _signatureStore;

    /// <summary>
    /// Initializes a new instance of the <see cref="WaiversController"/> class.
    /// </summary>
    public WaiversController(
        ICatalogManager<WaiverDocument> manager,
        WaiverSignatureStore signatureStore,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<WaiverDocument> displayManager,
        INotifier notifier,
        IHtmlLocalizer<WaiversController> htmlLocalizer,
        IStringLocalizer<WaiversController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
        _signatureStore = signatureStore;
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => WaiversPermissions.ManageWaivers;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["Waiver"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New waiver"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The waiver has been created."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The waiver has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The waiver has been deleted."];

    /// <inheritdoc/>
    protected override async Task<bool> CanDeleteAsync(WaiverDocument model)
    {
        if (await _signatureStore.CountForDocumentAsync(model.ItemId, HttpContext.RequestAborted) > 0)
        {
            await Notifier.WarningAsync(H["'{0}' has been signed, so it is kept as a record. Retire it instead: clear 'In use'.", model.Name]);

            return false;
        }

        // The signing links feature is optional.
        var requests = HttpContext.RequestServices.GetService<IWaiverSigningLinkService>() is { } links
            ? await links.ListBlockingAsync(model.ItemId, HttpContext.RequestAborted)
            : [];

        if (requests.Any(request => request.Status == SignatureRequestStatus.Signed))
        {
            await Notifier.WarningAsync(H["'{0}' was signed through a signing link, so it is kept as a record. Retire it instead: clear 'In use'.", model.Name]);

            return false;
        }

        if (requests.Count > 0)
        {
            await Notifier.WarningAsync(H.Plural(requests.Count, "A person still has a signing link to '{1}'. Revoke the signature request first, then delete the waiver.", "{0} people still have a signing link to '{1}'. Revoke their signature requests first, then delete the waiver.", model.Name));

            return false;
        }

        return true;
    }

    /// <summary>
    /// Lists the waiver documents.
    /// </summary>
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
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin(IndexRoute, IndexRouteName)]
    public Task<IActionResult> IndexFilterPost(ListCatalogEntryViewModel model, PagerParameters pagerParameters)
        => IndexFilterPostAsync(model, pagerParameters);

    /// <summary>
    /// Shows the editor of a new waiver document.
    /// </summary>
    [Admin("waivers/create", "WaiversCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    /// <summary>
    /// Saves a new waiver document, publishing its text as version 1.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("waivers/create", "WaiversCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    /// <summary>
    /// Shows the editor of a waiver document.
    /// </summary>
    [Admin("waivers/edit/{id}", "WaiversEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    /// <summary>
    /// Saves a waiver document; a changed text is published as its next version.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("waivers/edit/{id}", "WaiversEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    /// <summary>
    /// Deletes a waiver document no one has signed.
    /// </summary>
    [HttpPost]
    [Admin("waivers/delete/{id}", "WaiversDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
