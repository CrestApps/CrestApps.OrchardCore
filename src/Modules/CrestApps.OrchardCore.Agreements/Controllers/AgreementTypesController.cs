using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Core.Models;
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

namespace CrestApps.OrchardCore.Agreements.Controllers;

/// <summary>
/// Content &gt; Agreements &gt; Types: the templates new agreements are made from.
/// </summary>
[Admin]
public sealed class AgreementTypesController : CatalogAdminController<AgreementType>
{
    private const string IndexRoute = "agreements/types";
    private const string IndexRouteName = "AgreementTypesIndex";

    public AgreementTypesController(
        ICatalogManager<AgreementType> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<AgreementType> displayManager,
        INotifier notifier,
        IHtmlLocalizer<AgreementTypesController> htmlLocalizer,
        IStringLocalizer<AgreementTypesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    protected override Permission ManagePermission
        => AgreementsPermissions.ManageAgreementTypes;

    protected override LocalizedString CreateDisplayName
        => S["Agreement type"];

    protected override LocalizedString NewDisplayName
        => S["New agreement type"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The agreement type has been created."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The agreement type has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The agreement type has been deleted."];

    protected override string GetName(AgreementType entry)
        => entry.Name;

    protected override void SetName(AgreementType entry, string name)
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

    [Admin("agreements/types/create", "AgreementTypesCreate")]
    public Task<IActionResult> Create(string cloneId = null)
        => CreateAsync(cloneId);

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("agreements/types/create", "AgreementTypesCreate")]
    public Task<IActionResult> CreatePost(string cloneId = null)
        => CreatePostAsync(cloneId);

    [Admin("agreements/types/edit/{id}", "AgreementTypesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("agreements/types/edit/{id}", "AgreementTypesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("agreements/types/delete/{id}", "AgreementTypesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
