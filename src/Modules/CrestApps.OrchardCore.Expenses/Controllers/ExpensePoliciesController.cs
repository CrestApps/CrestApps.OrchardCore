using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Expenses.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Expenses.Controllers;

/// <summary>
/// Content &gt; Expenses &gt; Policies.
/// </summary>
[Admin]
public sealed class ExpensePoliciesController : CatalogAdminController<ExpensePolicy>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExpensePoliciesController"/> class.
    /// </summary>
    public ExpensePoliciesController(
        ICatalogManager<ExpensePolicy> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<ExpensePolicy> displayManager,
        INotifier notifier,
        IHtmlLocalizer<ExpensePoliciesController> htmlLocalizer,
        IStringLocalizer<ExpensePoliciesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => ExpensesPermissions.ManageExpensePolicies;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["Expense policy"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New expense policy"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The expense policy has been added. It applies to expenses saved from now on."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The expense policy has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The expense policy has been removed."];

    /// <inheritdoc/>
    protected override string GetName(ExpensePolicy entry)
        => entry?.Name;

    /// <summary>Lists the policies.</summary>
    [Admin("expenses/policies", "ExpensePoliciesIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    /// <summary>Shows the editor of a new policy.</summary>
    [Admin("expenses/policies/create", "ExpensePoliciesCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    /// <summary>Saves a new policy.</summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("expenses/policies/create", "ExpensePoliciesCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    /// <summary>Shows the editor of a policy.</summary>
    /// <param name="id">The policy's id.</param>
    [Admin("expenses/policies/edit/{id}", "ExpensePoliciesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    /// <summary>Saves a policy.</summary>
    /// <param name="id">The policy's id.</param>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("expenses/policies/edit/{id}", "ExpensePoliciesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    /// <summary>Deletes a policy.</summary>
    /// <param name="id">The policy's id.</param>
    [HttpPost]
    [Admin("expenses/policies/delete/{id}", "ExpensePoliciesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
