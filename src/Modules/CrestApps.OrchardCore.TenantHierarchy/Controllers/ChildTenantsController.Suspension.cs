using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.ViewModels;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.TenantHierarchy.Controllers;

/// <content>
/// Suspending a child tenant, keeping it suspended and resuming it.
/// </content>
public sealed partial class ChildTenantsController
{
    /// <summary>
    /// Shows the screen that suspends a child tenant, or that keeps one suspended that a workflow suspended.
    /// </summary>
    /// <param name="id">The registry entry identifier.</param>
    [HttpGet]
    [Admin("children/{id}/suspend", "TenantHierarchyChildrenSuspend")]
    public async Task<IActionResult> Suspend(string id)
    {
        if (!IsParent() || !await AuthorizeAsync(TenantHierarchyPermissions.ManageChildTenants))
        {
            return Forbid();
        }

        var info = await _broker.GetChildAsync(id);

        if (info is null || info.State == ChildTenantRuntimeState.ChangedByPlatform)
        {
            return NotFound();
        }

        return View(new ChildTenantSuspendViewModel
        {
            Info = info,
            Labels = _labelsProvider.GetLabels(),
        });
    }

    /// <summary>
    /// Suspends a child tenant.
    /// </summary>
    /// <param name="id">The registry entry identifier.</param>
    /// <param name="reason">Why it is suspended. It may be empty.</param>
    /// <param name="isMaintenance">Whether its visitors are told that it is down for maintenance.</param>
    [HttpPost]
    [ActionName(nameof(Suspend))]
    [Admin("children/{id}/suspend", "TenantHierarchyChildrenSuspend")]
    public Task<IActionResult> SuspendPost(string id, string reason, bool isMaintenance)
        => RunAsync(id, TenantHierarchyPermissions.ManageChildTenants, entryId => _manager.SuspendAsync(entryId, reason, isMaintenance), name => H["{0} was suspended.", name]);

    /// <summary>
    /// Keeps a child tenant suspended that a workflow suspended, so only a person resumes it.
    /// </summary>
    /// <param name="id">The registry entry identifier.</param>
    /// <param name="reason">Why it is kept suspended. It may be empty.</param>
    [HttpPost]
    [Admin("children/{id}/keep-suspended", "TenantHierarchyChildrenKeepSuspended")]
    public Task<IActionResult> KeepSuspended(string id, string reason)
        => RunAsync(id, TenantHierarchyPermissions.ManageChildTenants, entryId => _manager.HoldSuspensionAsync(entryId, reason), name => H["{0} stays suspended until a person resumes it.", name]);

    /// <summary>
    /// Resumes a suspended child tenant.
    /// </summary>
    /// <param name="id">The registry entry identifier.</param>
    [HttpPost]
    [Admin("children/{id}/resume", "TenantHierarchyChildrenResume")]
    public Task<IActionResult> Resume(string id)
        => RunAsync(id, TenantHierarchyPermissions.ManageChildTenants, _manager.ResumeAsync, name => H["{0} was resumed.", name]);
}
