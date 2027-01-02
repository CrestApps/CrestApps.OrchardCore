using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Core;
using CrestApps.OrchardCore.TenantHierarchy.Core.Provisioning;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.BackgroundJobs;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;
using OrchardCore.Setup.Services;

namespace CrestApps.OrchardCore.TenantHierarchy.Services;

public sealed partial class ChildTenantManager
{
    /// <summary>
    /// Removes a suspended child tenant, at once or after the grace period of the policy.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    public Task<TenantHierarchyResult> RemoveAsync(string entryId)
        => WithChildAsync(entryId, RemoveLockedAsync);

    /// <summary>
    /// Makes sure a child tenant is removed, or that its removal is scheduled when the policy has a grace period. One that
    /// runs is suspended first, and a setup that failed is given up.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="reason">Why it is removed, or <see langword="null"/>.</param>
    public async Task<ChildTenantStateChange> EnsureRemovedAsync(string entryId, string reason = null)
    {
        var changed = false;

        var result = await WithChildAsync(
            entryId,
            async info =>
            {
                (var removal, changed) = await EnsureRemovedLockedAsync(info, reason);

                return removal;
            },
            finishSetup: false);

        return new ChildTenantStateChange(result, changed, null);
    }

    private async Task<(TenantHierarchyResult Result, bool Changed)> EnsureRemovedLockedAsync(ChildTenantInfo info, string reason)
    {
        if (info.Entry.Status == ChildTenantStatus.PendingRemoval && info.State != ChildTenantRuntimeState.Running)
        {
            return (TenantHierarchyResult.Success, false);
        }

        if (IsChangedByPlatform(info))
        {
            return (ChangedByPlatform(), false);
        }

        if (info.Entry.Status == ChildTenantStatus.Failed && !info.HasSite)
        {
            var discarded = await RemoveNowAsync(info.Entry, isDiscard: true);

            return (discarded, discarded.Succeeded);
        }

        var isSuspended = false;

        if (info.State == ChildTenantRuntimeState.Running)
        {
            var suspended = await SuspendLockedAsync(info, reason);

            if (!suspended.Succeeded)
            {
                return (suspended, false);
            }

            isSuspended = true;

            if (await _broker.RefreshChildAsync(info.Entry.EntryId) is not { } offline)
            {
                return (NotFound(), true);
            }

            info = offline;
        }

        var removed = await RemoveLockedAsync(info);

        return (removed, isSuspended || removed.Succeeded);
    }

    private async Task<TenantHierarchyResult> RemoveLockedAsync(ChildTenantInfo info)
    {
        // One that is being removed while nobody holds its lock was interrupted, and is removed now.
        if (info.Entry.Status == ChildTenantStatus.Removing)
        {
            await HoldForRemovalAsync(info);

            return await RemoveNowAsync(info.Entry, isDiscard: false);
        }

        if (GetChangeRefusal(info) is { } refusal)
        {
            return refusal;
        }

        if (info.State == ChildTenantRuntimeState.Running)
        {
            return SuspendFirst();
        }

        await HoldForRemovalAsync(info);

        var graceDays = GetPolicy().RemovalGraceDays;

        if (graceDays > 0 && info.Entry.Status != ChildTenantStatus.PendingRemoval && info.State == ChildTenantRuntimeState.Suspended)
        {
            info.Entry.Status = ChildTenantStatus.PendingRemoval;
            info.Entry.RetainUntilUtc = _clock.UtcNow.AddDays(graceDays);
            info.Entry.IsRemovalBlocked = false;
            await _entryStore.SaveAsync(info.Entry);
            await EndSessionsOfChildAsync(info.Entry.EntryId);
            await RecordAsync(HierarchyAuditEventNames.RemovalScheduled, info.Entry, info.Entry.RetainUntilUtc?.ToString("u"));

            return TenantHierarchyResult.Success;
        }

        return await RemoveNowAsync(info.Entry, isDiscard: false);
    }

    // Who removes a child tenant takes over from the workflow that suspended it, also when the removal is canceled or fails.
    private async Task HoldForRemovalAsync(ChildTenantInfo info)
    {
        if (Hold(info))
        {
            await _entryStore.SaveAsync(info.Entry);
        }
    }

    /// <summary>
    /// Restores a child tenant that is pending removal. It stays suspended until it is resumed.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    public Task<TenantHierarchyResult> RestoreAsync(string entryId)
        => WithChildAsync(entryId, async info =>
        {
            if (info.Entry.Status != ChildTenantStatus.PendingRemoval)
            {
                return NotFound();
            }

            info.Entry.Status = ChildTenantStatus.Ready;
            info.Entry.RetainUntilUtc = null;
            info.Entry.IsRemovalBlocked = false;
            Hold(info);
            await _entryStore.SaveAsync(info.Entry);
            await RecordAsync(HierarchyAuditEventNames.Restored, info.Entry, null);

            return TenantHierarchyResult.Success;
        });

    /// <summary>
    /// Removes a child tenant whose setup failed, together with its registry entry.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    public Task<TenantHierarchyResult> DiscardAsync(string entryId)
        => WithChildAsync(entryId, info => info.Entry.Status == ChildTenantStatus.Failed
            ? RemoveNowAsync(info.Entry, isDiscard: true)
            : Task.FromResult(NotFound()));

    /// <summary>
    /// Removes the registry entry of a child tenant that the platform removed or moved to another parent. What an
    /// interrupted creation or removal left behind is removed with it.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    public Task<TenantHierarchyResult> DismissAsync(string entryId)
        => WithChildAsync(entryId, async info =>
        {
            if (info.State != ChildTenantRuntimeState.ChangedByPlatform)
            {
                return NotFound();
            }

            // An entry that never learned its tenant, or whose removal was interrupted, can leave a tenant or a database behind.
            if (string.IsNullOrEmpty(info.Entry.TenantId) || info.Entry.Status == ChildTenantStatus.Removing)
            {
                return info.Entry.Status == ChildTenantStatus.Provisioning && _clock.UtcNow - info.Entry.CreatedUtc < _interruptedAfter
                    ? ChildBusy()
                    : await RemoveNowAsync(info.Entry, isDiscard: true);
            }

            await DeleteEntryAsync(info.Entry);
            await RecordAsync(HierarchyAuditEventNames.Dismissed, info.Entry, null);

            return TenantHierarchyResult.Success;
        });

    /// <summary>
    /// Removes the child tenants whose grace period ended. One that is restored in the meantime, or that somebody is
    /// changing right now, is left alone.
    /// </summary>
    public async Task<int> RemoveDueAsync()
        => await ForEachAsync(
            (await _entryStore.ListDueForRemovalAsync(_clock.UtcNow)).Select(entry => entry.EntryId),
            static (manager, entryId) => manager.RemoveDueAsync(entryId));

    private async Task<bool> RemoveDueAsync(string entryId)
    {
        var result = await WithChildAsync(
            entryId,
            info => info.Entry.Status != ChildTenantStatus.PendingRemoval || info.Entry.RetainUntilUtc is not { } until || until > _clock.UtcNow
                ? Task.FromResult(NotFound())
                : RemoveNowAsync(info.Entry, isDiscard: false),
            _maintenanceLockWait);

        return result.Succeeded;
    }

    // Why the setup of a child tenant can be neither discarded nor repeated, or null. Both remove the tenant, so they are only
    // for one that never got a site. The caller holds the lock on the child tenant.
    private TenantHierarchyResult GetDiscardRefusal(ChildTenantInfo info)
        => info switch
        {
            null => NotFound(),
            { HasSite: true } => SiteExists(),
            { State: ChildTenantRuntimeState.Initializing } => ChildBusy(),
            _ => null,
        };

    // Removes the tenant and its database, then the entry. The caller holds the lock on the child tenant. A discard is for a
    // setup that failed, so it never removes a site that exists. An interrupted removal goes on the way it started.
    private async Task<TenantHierarchyResult> RemoveNowAsync(ChildTenantEntry entry, bool isDiscard)
    {
        var isInterrupted = entry.Status == ChildTenantStatus.Removing;
        var hasLeftovers = isInterrupted;
        isDiscard = isInterrupted ? entry.IsDiscarded : isDiscard;

        // An entry whose creation was interrupted may have a tenant it does not know, or a database only.
        if (string.IsNullOrEmpty(entry.TenantId))
        {
            hasLeftovers |= await _broker.LinkChildAsync(entry.EntryId) != ChildTenantLinkResult.Refused;
        }

        var info = await _broker.RefreshChildAsync(entry.EntryId);

        if (info is null)
        {
            return NotFound();
        }

        if (info.State == ChildTenantRuntimeState.Initializing)
        {
            return ChildBusy();
        }

        if (info.State == ChildTenantRuntimeState.Running || (isDiscard && info.HasSite))
        {
            var refusal = isDiscard ? SiteExists() : SuspendFirst();

            if (isInterrupted)
            {
                // Somebody turned the site on after the removal was interrupted. The removal ends here, so the child tenant can
                // be changed again.
                entry.Status = isDiscard ? ChildTenantStatus.Failed : ChildTenantStatus.Ready;
                entry.Error = isDiscard ? refusal.Error : null;
                entry.IsDiscarded = false;
                await _entryStore.SaveAsync(entry);
                await RecordAsync(HierarchyAuditEventNames.RemovalFailed, entry, refusal.Error);
            }
            else if (entry.Status == ChildTenantStatus.PendingRemoval && !entry.IsRemovalBlocked)
            {
                // Somebody turned the site on during the grace period. The maintenance comes back every few minutes, so this
                // is recorded once.
                entry.IsRemovalBlocked = true;
                await _entryStore.SaveAsync(entry);
                await RecordAsync(HierarchyAuditEventNames.RemovalFailed, entry, S["The site of the {0} is on again, so it was not removed.", _labelsProvider.GetLabels().ChildLower]);
            }

            return refusal;
        }

        // What the platform removed or moved is no longer this parent's to remove.
        if (hasLeftovers || info.State != ChildTenantRuntimeState.ChangedByPlatform)
        {
            var previousStatus = entry.Status;
            entry.Status = ChildTenantStatus.Removing;
            entry.IsDiscarded = isDiscard;
            entry.IsRemovalBlocked = false;
            await _entryStore.SaveAsync(entry);
            await _entryStore.SaveChangesAsync();

            var result = await _broker.RemoveChildAsync(entry.EntryId);

            entry = await _entryStore.FindByEntryIdAsync(entry.EntryId);

            if (!result.Succeeded)
            {
                entry.Status = previousStatus;
                entry.IsDiscarded = isInterrupted && isDiscard;
                await _entryStore.SaveAsync(entry);
                await RecordAsync(HierarchyAuditEventNames.RemovalFailed, entry, result.Error);

                return result;
            }
        }

        await DeleteEntryAsync(entry);
        await RecordAsync(HierarchyAuditEventNames.Removed, entry, entry.Host);

        return TenantHierarchyResult.Success;
    }

    private async Task DeleteEntryAsync(ChildTenantEntry entry)
    {
        await EndSessionsOfChildAsync(entry.EntryId);
        await _grantStore.DeleteForChildAsync(entry.EntryId);
        _entryStore.Delete(entry);
    }

    private async Task EndSessionsOfChildAsync(string entryId)
    {
        foreach (var session in await _sessionStore.ListOpenByChildAsync(entryId))
        {
            session.EndedUtc = _clock.UtcNow;
            session.EndReason = DelegatedSessionRules.ChildRemoved;
            await _sessionStore.SaveAsync(session);
        }
    }
}
