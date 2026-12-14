using CrestApps.OrchardCore.AccountingSync.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.AccountingSync.ViewModels;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AccountingSync.Controllers;

[Admin]
public sealed class AccountingMappingsController : CatalogAdminController<AccountingMapping>
{
    private readonly AccountingMappingStore _store;
    private readonly IShapeFactory _shapeFactory;

    public AccountingMappingsController(
        IAccountingMappingManager manager,
        AccountingMappingStore store,
        IShapeFactory shapeFactory,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<AccountingMapping> displayManager,
        INotifier notifier,
        IHtmlLocalizer<AccountingMappingsController> htmlLocalizer,
        IStringLocalizer<AccountingMappingsController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
        _store = store;
        _shapeFactory = shapeFactory;
    }

    protected override Permission ManagePermission
        => AccountingSyncPermissions.ManageAccountingSync;

    protected override LocalizedString CreateDisplayName
        => S["Accounting mapping"];

    protected override LocalizedString NewDisplayName
        => S["New accounting mapping"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The mapping has been added."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The mapping has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The mapping has been removed."];

    protected override string GetName(AccountingMapping entry)
        => string.IsNullOrWhiteSpace(entry?.LocalName) ? entry?.LocalId : entry.LocalName;

    [Admin("accounting-sync/mappings", "AccountingMappingsIndex")]
    public async Task<IActionResult> Index(string q, string kind, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, mappings) = await _store.PageAsync(kind, q, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);

        var routeData = new RouteData();

        if (!string.IsNullOrWhiteSpace(q))
        {
            routeData.Values.TryAdd("q", q);
        }

        if (!string.IsNullOrEmpty(kind))
        {
            routeData.Values.TryAdd("kind", kind);
        }

        var model = new AccountingMappingsIndexViewModel
        {
            Search = q,
            Kind = kind,
            List = new AdminListContext<AccountingMapping>
            {
                Source = mappings,
                Pager = (IShape)await _shapeFactory.PagerAsync(pager, count, routeData),
            },
        };

        var kinds = new List<SelectListItem>
        {
            new(S["Every kind"], string.Empty, string.IsNullOrEmpty(kind)),
            new(S["Customers"], AccountingSyncConstants.MappingKinds.Customer, kind == AccountingSyncConstants.MappingKinds.Customer),
            new(S["Items"], AccountingSyncConstants.MappingKinds.Item, kind == AccountingSyncConstants.MappingKinds.Item),
            new(S["Tax codes"], AccountingSyncConstants.MappingKinds.TaxCode, kind == AccountingSyncConstants.MappingKinds.TaxCode),
        };

        model.List.ToolbarActions = await _shapeFactory.CreateAdminListFiltersAsync("AccountingMappings", "accounting-mappings-filter", new AdminListFilter("kind", kinds, S["Filter by kind"], S["Kind"]));

        return View(model);
    }

    [Admin("accounting-sync/mappings/create", "AccountingMappingsCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("accounting-sync/mappings/create", "AccountingMappingsCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    [Admin("accounting-sync/mappings/edit/{id}", "AccountingMappingsEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("accounting-sync/mappings/edit/{id}", "AccountingMappingsEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("accounting-sync/mappings/delete/{id}", "AccountingMappingsDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
