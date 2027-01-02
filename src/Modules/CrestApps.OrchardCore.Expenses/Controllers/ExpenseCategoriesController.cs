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
/// Content &gt; Expenses &gt; Categories.
/// </summary>
[Admin]
public sealed class ExpenseCategoriesController : CatalogAdminController<ExpenseCategory>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExpenseCategoriesController"/> class.
    /// </summary>
    public ExpenseCategoriesController(
        ICatalogManager<ExpenseCategory> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<ExpenseCategory> displayManager,
        INotifier notifier,
        IHtmlLocalizer<ExpenseCategoriesController> htmlLocalizer,
        IStringLocalizer<ExpenseCategoriesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => ExpensesPermissions.ManageExpensePolicies;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["Expense category"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New expense category"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The expense category has been added."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The expense category has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The expense category has been removed."];

    /// <inheritdoc/>
    protected override string GetName(ExpenseCategory entry)
        => entry?.Name;

    /// <summary>Lists the categories.</summary>
    [Admin("expenses/categories", "ExpenseCategoriesIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    /// <summary>Shows the editor of a new category.</summary>
    [Admin("expenses/categories/create", "ExpenseCategoriesCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    /// <summary>Saves a new category.</summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("expenses/categories/create", "ExpenseCategoriesCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    /// <summary>Shows the editor of a category.</summary>
    /// <param name="id">The category's id.</param>
    [Admin("expenses/categories/edit/{id}", "ExpenseCategoriesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    /// <summary>Saves a category.</summary>
    /// <param name="id">The category's id.</param>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("expenses/categories/edit/{id}", "ExpenseCategoriesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    /// <summary>Deletes a category.</summary>
    /// <param name="id">The category's id.</param>
    [HttpPost]
    [Admin("expenses/categories/delete/{id}", "ExpenseCategoriesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
