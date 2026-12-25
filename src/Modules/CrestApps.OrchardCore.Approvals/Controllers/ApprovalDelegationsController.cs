using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Core.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Approvals.Controllers;

/// <summary>
/// Approvals › Delegations: who decides in an approver's place, and for which days.
/// </summary>
[Admin]
public sealed class ApprovalDelegationsController : CatalogAdminController<ApprovalDelegation>
{
    public ApprovalDelegationsController(
        ICatalogManager<ApprovalDelegation> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<ApprovalDelegation> displayManager,
        INotifier notifier,
        IHtmlLocalizer<ApprovalDelegationsController> htmlLocalizer,
        IStringLocalizer<ApprovalDelegationsController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    protected override Permission ManagePermission
        => ApprovalsPermissions.ManageApprovalDelegations;

    protected override LocalizedString CreateDisplayName
        => S["Approval delegation"];

    protected override LocalizedString NewDisplayName
        => S["New approval delegation"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The delegation has been added. Requests still open ask the delegate from its first day."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The delegation has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The delegation has been removed. Decisions already made on its behalf stay."];

    /// <inheritdoc/>
    protected override string GetName(ApprovalDelegation entry)
        => entry is null ? null : S["{0} to {1}", entry.DelegatorName ?? entry.DelegatorUserId, entry.DelegateName ?? entry.DelegateUserId].Value;

    /// <inheritdoc/>
    protected override IEnumerable<ApprovalDelegation> OrderAll(IEnumerable<ApprovalDelegation> entries)
        => entries.OrderByDescending(entry => entry.StartsOn).ThenBy(entry => entry.DelegatorName, StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc/>
    protected override Task<bool> InitializeNewAsync(ApprovalDelegation model)
    {
        model.CreatedById = User.FindFirstValue(ClaimTypes.NameIdentifier);

        return Task.FromResult(true);
    }

    [Admin("approvals/delegations", "ApprovalDelegationsIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    [Admin("approvals/delegations/create", "ApprovalDelegationsCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("approvals/delegations/create", "ApprovalDelegationsCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    [Admin("approvals/delegations/edit/{id}", "ApprovalDelegationsEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("approvals/delegations/edit/{id}", "ApprovalDelegationsEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("approvals/delegations/delete/{id}", "ApprovalDelegationsDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
