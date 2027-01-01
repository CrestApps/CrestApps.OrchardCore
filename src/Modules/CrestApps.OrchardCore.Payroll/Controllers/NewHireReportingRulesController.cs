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
/// Payroll › Management › New hire rules: the days to report a new hire.
/// </summary>
[Admin]
[Feature(PayrollConstants.Features.Payroll)]
public sealed class NewHireReportingRulesController : CatalogAdminController<NewHireReportingRule>
{
    public NewHireReportingRulesController(
        INewHireReportingRuleManager manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<NewHireReportingRule> displayManager,
        INotifier notifier,
        IHtmlLocalizer<NewHireReportingRulesController> htmlLocalizer,
        IStringLocalizer<NewHireReportingRulesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    protected override Permission ManagePermission
        => PayrollPermissions.ManagePaySetup;

    protected override LocalizedString CreateDisplayName
        => S["New hire rule"];

    protected override LocalizedString NewDisplayName
        => S["New new hire rule"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The new hire rule has been added."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The new hire rule has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The new hire rule has been removed."];

    /// <inheritdoc/>
    protected override string GetName(NewHireReportingRule entry)
        => entry.Jurisdiction;

    /// <inheritdoc/>
    protected override IEnumerable<NewHireReportingRule> OrderAll(IEnumerable<NewHireReportingRule> entries)
        => entries.OrderBy(entry => entry.Jurisdiction, StringComparer.Ordinal).ThenByDescending(entry => entry.FirstDay);

    [Admin("payroll/new-hire-rules", "NewHireReportingRulesIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    [Admin("payroll/new-hire-rules/create", "NewHireReportingRulesCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("payroll/new-hire-rules/create", "NewHireReportingRulesCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    [Admin("payroll/new-hire-rules/edit/{id}", "NewHireReportingRulesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("payroll/new-hire-rules/edit/{id}", "NewHireReportingRulesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("payroll/new-hire-rules/delete/{id}", "NewHireReportingRulesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
