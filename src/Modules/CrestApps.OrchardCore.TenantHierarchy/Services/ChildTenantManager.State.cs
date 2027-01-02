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
    /// Makes sure a child tenant is suspended. One that is suspended already, or that never ran because its setup
    /// failed, is left as it is.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="reason">Why it is suspended, or <see langword="null"/>.</param>
    public async Task<ChildTenantStateChange> EnsureSuspendedAsync(string entryId, string reason = null)
    {
        var changed = false;
        ChildTenantSuspension suspension = null;

        var result = await WithChildAsync(entryId, async info =>
        {
            suspension = info.Suspension;

            if (IsOffline(info))
            {
                return TenantHierarchyResult.Success;
            }

            if (IsChangedByPlatform(info))
            {
                return ChangedByPlatform();
            }

            var suspended = await SuspendLockedAsync(info, reason);
            changed = suspended.Succeeded;
            suspension = (await _entryStore.FindByEntryIdAsync(entryId))?.Suspension;

            return suspended;
        }, finishSetup: false);

        return new ChildTenantStateChange(result, changed, suspension);
    }

    /// <summary>
    /// Makes sure a child tenant is running. One that is running already is left as it is.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="includeSuspendedByPerson">
    /// Whether a child tenant that a person suspended, or that a person keeps suspended, is resumed too. When it is
    /// <see langword="false"/>, only a suspension an automation made is lifted.
    /// </param>
    public async Task<ChildTenantStateChange> EnsureResumedAsync(string entryId, bool includeSuspendedByPerson = false)
    {
        var changed = false;
        ChildTenantSuspension suspension = null;

        var result = await WithChildAsync(entryId, async info =>
        {
            suspension = info.Suspension;

            if (info.State == ChildTenantRuntimeState.Running && info.Entry.Status == ChildTenantStatus.Ready)
            {
                return TenantHierarchyResult.Success;
            }

            if (GetResumeRefusal(info, includeSuspendedByPerson) is { } refusal)
            {
                return refusal;
            }

            var resumed = await ResumeLockedAsync(info);
            changed = resumed.Succeeded;

            return resumed;
        });

        return new ChildTenantStateChange(result, changed, suspension);
    }

    /// <summary>
    /// Returns whether nobody can use a child tenant, so an automation that suspends it has nothing to do.
    /// </summary>
    /// <param name="info">The child tenant.</param>
    public static bool IsOffline(ChildTenantInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);

        // What the entry says does not decide alone: a child tenant that is being removed can still be online.
        return info.State == ChildTenantRuntimeState.Suspended ||
            (info.Entry.Status is ChildTenantStatus.Failed or ChildTenantStatus.Removing && info.State == ChildTenantRuntimeState.Uninitialized) ||
            (info.Entry.Status == ChildTenantStatus.Failed && string.IsNullOrEmpty(info.Entry.TenantId));
    }

    /// <summary>
    /// Returns why an automation cannot resume a child tenant that is not running, or <see langword="null"/>.
    /// </summary>
    /// <param name="info">The child tenant.</param>
    /// <param name="includeSuspendedByPerson">Whether a suspension a person made may be lifted.</param>
    public TenantHierarchyResult GetResumeRefusal(ChildTenantInfo info, bool includeSuspendedByPerson)
    {
        ArgumentNullException.ThrowIfNull(info);

        if (IsChangedByPlatform(info))
        {
            return ChangedByPlatform();
        }

        if (info.Entry.Status == ChildTenantStatus.PendingRemoval)
        {
            return RestoreFirst();
        }

        if (info.Entry.Status == ChildTenantStatus.Failed)
        {
            return TenantHierarchyResult.Failure(S["The setup of the {0} failed, so it cannot be resumed.", _labelsProvider.GetLabels().ChildLower]);
        }

        if (GetChangeRefusal(info) is { } refusal)
        {
            return refusal;
        }

        return includeSuspendedByPerson || info.Suspension?.CanBeLiftedByAutomation == true
            ? null
            : TenantHierarchyResult.Failure(DescribeKeptSuspension(info.Suspension));
    }

    /// <summary>
    /// Suspends a child tenant. Its own users are stopped too.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="reason">Why it is suspended, or <see langword="null"/>.</param>
    public Task<TenantHierarchyResult> SuspendAsync(string entryId, string reason = null, bool isMaintenance = false)
        => WithChildAsync(entryId, info => SuspendLockedAsync(info, reason, isMaintenance), finishSetup: false);

    private async Task<TenantHierarchyResult> SuspendLockedAsync(ChildTenantInfo info, string reason, bool isMaintenance = false)
    {
        // A site that runs although its setup was not finished can be suspended: nobody works on it, because its lock is held.
        var isUnfinished = info.Entry.Status == ChildTenantStatus.Provisioning && info.State == ChildTenantRuntimeState.Running;

        if (!isUnfinished && GetChangeRefusal(info) is { } refusal)
        {
            return refusal;
        }

        var entryId = info.Entry.EntryId;
        var result = await _broker.SuspendChildAsync(entryId, isMaintenance);

        if (!result.Succeeded || await _broker.GetChildAsync(entryId) is not { } suspended)
        {
            return result;
        }

        // Who suspended it is saved last, with the version of the settings that made it offline. Were the application to stop
        // before this, the child tenant would wait for a person, which is the safe side.
        var entry = suspended.Entry;
        entry.Suspension = new ChildTenantSuspension
        {
            IsByAutomation = _actor is not null && string.IsNullOrEmpty(_actor.UserId),
            ByName = GetActor().UserName,
            Reason = ChildTenantSuspension.NormalizeReason(reason),
            IsMaintenance = isMaintenance,
            SuspendedUtc = _clock.UtcNow,
            SettingsVersionId = suspended.SettingsVersionId,
        };
        await _entryStore.SaveAsync(entry);
        await RecordAsync(HierarchyAuditEventNames.Suspended, entry, entry.Suspension.Reason);

        if (isUnfinished)
        {
            await _entryStore.SaveChangesAsync();
            await SetupLockedAsync(entryId);
        }

        return result;
    }

    /// <summary>
    /// Keeps a child tenant suspended that an automation suspended: from now on it is resumed by a person only, as if that
    /// person had suspended it.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="reason">Why it is kept suspended, or <see langword="null"/>.</param>
    public Task<TenantHierarchyResult> HoldSuspensionAsync(string entryId, string reason = null)
        => WithChildAsync(entryId, async info =>
        {
            if (GetChangeRefusal(info) is { } refusal)
            {
                return refusal;
            }

            if (info.State != ChildTenantRuntimeState.Suspended)
            {
                return TenantHierarchyResult.Failure(S["Only a suspended {0} can be kept suspended.", _labelsProvider.GetLabels().ChildLower]);
            }

            if (Hold(info, reason))
            {
                await _entryStore.SaveAsync(info.Entry);
                await RecordAsync(HierarchyAuditEventNames.SuspensionHeld, info.Entry, info.Entry.Suspension.HoldReason);
            }

            return TenantHierarchyResult.Success;
        });

    // Keeps a suspension an automation made for the person who acts. Returns whether anything changed. The version of the
    // settings does not matter here: while the platform saves a policy, the suspension does not name the new one yet.
    private bool Hold(ChildTenantInfo info, string reason = null)
    {
        if (_actor is not null ||
            info.State != ChildTenantRuntimeState.Suspended ||
            info.Entry.Suspension is not { CanBeLiftedByAutomation: true } suspension)
        {
            return false;
        }

        suspension.HeldByName = GetActor().UserName;
        suspension.HoldReason = ChildTenantSuspension.NormalizeReason(reason);
        suspension.HeldUtc = _clock.UtcNow;

        return true;
    }

    /// <summary>
    /// Resumes a suspended child tenant, whoever suspended it.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    public Task<TenantHierarchyResult> ResumeAsync(string entryId)
        => WithChildAsync(entryId, ResumeLockedAsync);

    private async Task<TenantHierarchyResult> ResumeLockedAsync(ChildTenantInfo info)
    {
        if (info.Entry.Status == ChildTenantStatus.PendingRemoval)
        {
            return RestoreFirst();
        }

        if (GetChangeRefusal(info) is { } refusal)
        {
            return refusal;
        }

        var entryId = info.Entry.EntryId;
        var result = await _broker.ResumeChildAsync(entryId);

        if (result.Succeeded && await _entryStore.FindByEntryIdAsync(entryId) is { } entry)
        {
            entry.Suspension = null;
            await _entryStore.SaveAsync(entry);
            await RecordAsync(HierarchyAuditEventNames.Resumed, entry, null);
        }

        return result;
    }

    /// <summary>
    /// Reloads a child tenant.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    public Task<TenantHierarchyResult> ReloadAsync(string entryId)
        => WithChildAsync(entryId, async info =>
        {
            if (GetChangeRefusal(info) is { } refusal)
            {
                return refusal;
            }

            var result = await _broker.ReloadChildAsync(entryId);

            if (result.Succeeded)
            {
                await RecordAsync(HierarchyAuditEventNames.Reloaded, info.Entry, null);
            }

            return result;
        });

    private string DescribeKeptSuspension(ChildTenantSuspension suspension)
    {
        var child = _labelsProvider.GetLabels().ChildLower;

        if (suspension is null)
        {
            return S["Nothing records who suspended the {0}, so only a person resumes it.", child];
        }

        var (name, reason) = suspension.HeldUtc is null
            ? (suspension.ByName, suspension.Reason)
            : (suspension.HeldByName, suspension.HoldReason);

        name ??= S["A person"];

        if (suspension.HeldUtc is null)
        {
            return string.IsNullOrEmpty(reason)
                ? S["{0} suspended the {1}, so only a person resumes it.", name, child]
                : S["{0} suspended the {1}, so only a person resumes it. The reason: {2}", name, child, reason];
        }

        return string.IsNullOrEmpty(reason)
            ? S["{0} keeps the {1} suspended, so only a person resumes it.", name, child]
            : S["{0} keeps the {1} suspended, so only a person resumes it. The reason: {2}", name, child, reason];
    }
}
