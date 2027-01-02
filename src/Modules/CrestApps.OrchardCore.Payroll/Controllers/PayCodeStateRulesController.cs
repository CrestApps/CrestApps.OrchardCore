using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Payroll.Controllers;

/// <summary>
/// Payroll › Management › State pay rules: the pay a state counts differently.
/// </summary>
[Admin]
[Feature(PayrollConstants.Features.Payroll)]
public sealed class PayCodeStateRulesController : CatalogAdminController<PayCodeStateRule>
{
    public PayCodeStateRulesController(
        IPayCodeStateRuleManager manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<PayCodeStateRule> displayManager,
        INotifier notifier,
        IHtmlLocalizer<PayCodeStateRulesController> htmlLocalizer,
        IStringLocalizer<PayCodeStateRulesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    protected override Permission ManagePermission
        => PayrollPermissions.ManagePaySetup;

    protected override LocalizedString CreateDisplayName
        => S["State pay rule"];

    protected override LocalizedString NewDisplayName
        => S["New state pay rule"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The state pay rule has been added."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The state pay rule has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The state pay rule has been removed."];

    /// <inheritdoc/>
    protected override string GetName(PayCodeStateRule entry)
        => S["{0} rule", entry.Jurisdiction];

    /// <inheritdoc/>
    protected override IEnumerable<PayCodeStateRule> OrderAll(IEnumerable<PayCodeStateRule> entries)
        => entries.OrderBy(entry => entry.Jurisdiction, StringComparer.Ordinal).ThenBy(entry => entry.Category, StringComparer.Ordinal).ThenByDescending(entry => entry.FirstDay);

    [Admin("payroll/state-pay-rules", "PayCodeStateRulesIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    [Admin("payroll/state-pay-rules/create", "PayCodeStateRulesCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("payroll/state-pay-rules/create", "PayCodeStateRulesCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    [Admin("payroll/state-pay-rules/edit/{id}", "PayCodeStateRulesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("payroll/state-pay-rules/edit/{id}", "PayCodeStateRulesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("payroll/state-pay-rules/delete/{id}", "PayCodeStateRulesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
