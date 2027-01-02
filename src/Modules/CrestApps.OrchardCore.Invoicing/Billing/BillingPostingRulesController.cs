using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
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

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Commerce &gt; Billing Posting Rules: the automatic posting rules of billing review.
/// </summary>
[Admin]
[Feature(InvoicingConstants.Features.Billing)]
public sealed class BillingPostingRulesController : CatalogAdminController<BillingPostingRule>
{
    public BillingPostingRulesController(
        ICatalogManager<BillingPostingRule> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<BillingPostingRule> displayManager,
        INotifier notifier,
        IHtmlLocalizer<BillingPostingRulesController> htmlLocalizer,
        IStringLocalizer<BillingPostingRulesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => InvoicingPermissions.ReviewBilling;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["Posting rule"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New posting rule"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The posting rule has been added. It runs every hour."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The posting rule has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The posting rule has been removed."];

    /// <inheritdoc/>
    protected override string GetName(BillingPostingRule entry)
        => entry?.Name;

    /// <summary>
    /// Lists the posting rules.
    /// </summary>
    [Admin("commerce/billing-posting-rules", "BillingPostingRulesIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    /// <summary>
    /// Shows the editor of a new posting rule.
    /// </summary>
    [Admin("commerce/billing-posting-rules/create", "BillingPostingRulesCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    /// <summary>
    /// Saves a new posting rule.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("commerce/billing-posting-rules/create", "BillingPostingRulesCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    /// <summary>
    /// Shows the editor of a posting rule.
    /// </summary>
    /// <param name="id">The rule's id.</param>
    [Admin("commerce/billing-posting-rules/edit/{id}", "BillingPostingRulesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    /// <summary>
    /// Saves a posting rule.
    /// </summary>
    /// <param name="id">The rule's id.</param>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("commerce/billing-posting-rules/edit/{id}", "BillingPostingRulesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    /// <summary>
    /// Deletes a posting rule.
    /// </summary>
    /// <param name="id">The rule's id.</param>
    [HttpPost]
    [Admin("commerce/billing-posting-rules/delete/{id}", "BillingPostingRulesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
