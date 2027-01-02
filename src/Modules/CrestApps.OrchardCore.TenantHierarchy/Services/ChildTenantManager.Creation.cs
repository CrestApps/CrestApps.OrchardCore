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
    /// Creates a child tenant: it checks the quota under a lock, places the database, writes the registry entry and
    /// the shell settings. The setup runs afterwards, see <see cref="ScheduleSetup(string)"/>.
    /// </summary>
    /// <param name="request">The creation request.</param>
    public async Task<(TenantHierarchyResult Result, ChildTenantEntry Entry)> CreateAsync(CreateChildTenantRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (GetCreationRefusal() is { } refusal)
        {
            return (refusal, null);
        }

        var errors = await ValidateCreateAsync(request);

        if (errors.Count > 0)
        {
            return (TenantHierarchyResult.Failure(errors.Values.First()), null);
        }

        (var locker, var locked) = await LockCreationAsync();

        if (!locked)
        {
            return (CreationBusy(), null);
        }

        await using (locker)
        {
            return await CreateLockedAsync(request, null);
        }
    }

    /// <summary>
    /// Makes sure the child tenant an automated request asks for exists and is set up, however often and from however
    /// many places the request is repeated. The request is recognized by its creation key, or by its address together
    /// with its owner. A child tenant whose setup failed is created again, and one whose setup never ran is set up.
    /// </summary>
    /// <param name="request">The creation request, with a creation key, an owner or both.</param>
    public async Task<EnsureChildTenantResult> EnsureCreatedAsync(CreateChildTenantRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (GetCreationRefusal() is { } refusal)
        {
            return EnsureChildTenantResult.Failed(refusal);
        }

        var created = false;

        for (var attempt = 0; attempt < MaxEnsureAttempts; attempt++)
        {
            var (result, entry, isNew) = await FindOrCreateAsync(request);

            if (!result.Succeeded)
            {
                return EnsureChildTenantResult.Failed(result);
            }

            created |= isNew;

            var (setup, current, isRecreated) = await EnsureSetupAsync(entry.EntryId);

            created |= isRecreated;

            if (setup is not null)
            {
                return new EnsureChildTenantResult(setup, current, created);
            }

            // The entry was replaced, here or by another run, so the request is looked up again.
        }

        return EnsureChildTenantResult.Failed(ChildBusy());
    }

    // Creates the child tenant. The caller holds the creation lock and has validated the request. A failed child tenant the
    // new one replaces is removed once nothing but writing the new one is left.
    private async Task<(TenantHierarchyResult Result, ChildTenantEntry Entry)> CreateLockedAsync(CreateChildTenantRequest request, ChildTenantEntry replaced)
    {
        var labels = _labelsProvider.GetLabels();
        var policy = GetPolicy();
        var slug = request.Slug.Trim().ToLowerInvariant();
        var count = await _entryStore.CountAsync();

        if (count - (replaced is null ? 0 : 1) >= policy.MaxChildren)
        {
            return (TenantHierarchyResult.Failure(S["You have reached the limit of {0} {1}. Remove one, or ask the platform administrator for a higher limit.", policy.MaxChildren, labels.ChildrenLower]), null);
        }

        if (await _entryStore.FindBySlugAsync(slug) is { } sameSlug && sameSlug.EntryId != replaced?.EntryId)
        {
            return (TenantHierarchyResult.Failure(S["This address is already in use."]), null);
        }

        var actor = GetActor();
        var entry = new ChildTenantEntry
        {
            EntryId = IdGenerator.GenerateId(),
            TenantName = TenantHierarchyNaming.GenerateTenantName(),
            Slug = slug,
            DisplayName = request.DisplayName.Trim(),
            Description = request.Description?.Trim(),
            Host = TenantHierarchyNaming.BuildHost(GetHostPattern(), slug),
            Owner = _ownerService.Normalize(request.Owner),
            CreationKey = request.CreationKey,
            Plan = request.Plan,
            RecipeName = request.RecipeName,
            Status = ChildTenantStatus.Provisioning,
            DatabaseStrategy = policy.DatabaseStrategy,
            DatabasePool = policy.DatabasePool,
            CreatedUtc = _clock.UtcNow,
            CreatedById = request.ActorUserId ?? actor.UserId,
            CreatedByName = request.ActorUserName ?? actor.UserName,
        };

        var database = await ProvisionDatabaseAsync(entry, policy);

        if (!database.Succeeded)
        {
            return (TenantHierarchyResult.Failure(database.Error), null);
        }

        entry.ProvisionedResource = database.ProvisionedResource;

        if (replaced is not null)
        {
            var removal = await RemoveNowAsync(replaced, isDiscard: true);

            if (!removal.Succeeded)
            {
                await DeprovisionDatabaseAsync(entry);

                return (removal, null);
            }
        }

        await _entryStore.SaveAsync(entry);
        await _entryStore.SaveChangesAsync();

        var result = await _broker.CreateChildSettingsAsync(entry.EntryId, database);

        // Committed before anything else, so the entry knows its tenant even when the application stops here.
        await _entryStore.SaveChangesAsync();
        entry = await _entryStore.FindByEntryIdAsync(entry.EntryId);

        if (!result.Succeeded)
        {
            if (replaced is null)
            {
                _entryStore.Delete(entry);
                await _entryStore.SaveChangesAsync();
                await DeprovisionDatabaseAsync(entry);
            }
            else
            {
                // The child tenant it replaces is gone, so the entry stays to show what happened and to be retried.
                entry.Status = ChildTenantStatus.Failed;
                entry.Error = result.Error;
                await _entryStore.SaveAsync(entry);
                await RecordAsync(HierarchyAuditEventNames.SetupFailed, entry, result.Error);
                await _entryStore.SaveChangesAsync();
            }

            return (result, null);
        }

        await RecordAsync(HierarchyAuditEventNames.Created, entry, $"{entry.Host} ({entry.RecipeName})");
        await _entryStore.SaveChangesAsync();

        return (TenantHierarchyResult.Success, entry);
    }

    /// <summary>
    /// Creates a child tenant whose setup failed again, with the same name, address and recipe, and sets it up.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    public async Task<(TenantHierarchyResult Result, ChildTenantEntry Entry)> RetryAsync(string entryId)
    {
        ChildTenantEntry created = null;

        var result = await WithChildAsync(entryId, async info =>
        {
            (var retry, created) = await RetryLockedAsync(info.Entry);

            return retry;
        });

        return (result, created);
    }

    // The failed child tenant is removed only once the new one is certain to be allowed: the creation lock is held, every
    // rule is checked and the new database exists. The lock on the child tenant is always taken before the creation lock.
    private async Task<(TenantHierarchyResult Result, ChildTenantEntry Entry)> RetryLockedAsync(ChildTenantEntry entry)
    {
        if (entry.Status != ChildTenantStatus.Failed)
        {
            return (NotFound(), null);
        }

        if (GetCreationRefusal() is { } refusal)
        {
            return (refusal, null);
        }

        var entryId = entry.EntryId;
        (var locker, var locked) = await LockCreationAsync();

        if (!locked)
        {
            return (CreationBusy(), null);
        }

        await using (locker)
        {
            // Taking the lock saved the session, which lets go of the entry.
            entry = await _entryStore.FindByEntryIdAsync(entryId);

            if (GetDiscardRefusal(await _broker.RefreshChildAsync(entryId)) is { } siteRefusal)
            {
                return (siteRefusal, null);
            }

            if (!(await GetAllowedRecipesAsync()).Any(recipe => string.Equals(recipe.Name, entry.RecipeName, StringComparison.OrdinalIgnoreCase)))
            {
                return (TenantHierarchyResult.Failure(S["The setup recipe '{0}' is not available.", entry.RecipeName]), null);
            }

            var errors = new Dictionary<string, string>(StringComparer.Ordinal);
            await ValidateSlugAsync(entry.Slug, entry, errors);

            if (errors.Count > 0)
            {
                return (TenantHierarchyResult.Failure(errors.Values.First()), null);
            }

            if (await _broker.CheckPlanAsync(entry.Plan) is { Succeeded: false } planRefusal)
            {
                return (planRefusal, null);
            }

            return await CreateLockedAsync(
                new CreateChildTenantRequest
                {
                    DisplayName = entry.DisplayName,
                    Slug = entry.Slug,
                    Description = entry.Description,
                    RecipeName = entry.RecipeName,
                    Owner = entry.Owner,
                    CreationKey = entry.CreationKey,
                    Plan = entry.Plan,
                },
                entry);
        }
    }

    private async Task<(TenantHierarchyResult Result, ChildTenantEntry Entry, bool IsNew)> FindOrCreateAsync(CreateChildTenantRequest request)
    {
        (var locker, var locked) = await LockCreationAsync();

        if (!locked)
        {
            return (CreationBusy(), null, false);
        }

        await using (locker)
        {
            if (await FindRequestedAsync(request) is { } existing)
            {
                if (!string.IsNullOrEmpty(existing.TenantId) || existing.Status != ChildTenantStatus.Provisioning)
                {
                    return (TenantHierarchyResult.Success, existing, false);
                }

                // Every creation holds the creation lock, so the one of this entry was interrupted.
                var link = await LinkInterruptedAsync(existing);

                if (!link.Succeeded)
                {
                    return (link, null, false);
                }

                existing = await _entryStore.FindByEntryIdAsync(existing.EntryId);

                if (existing is not null)
                {
                    return (TenantHierarchyResult.Success, existing, false);
                }
            }

            if (await _ownerService.ValidateAsync(request.Owner) is { } ownerError)
            {
                return (TenantHierarchyResult.Failure(ownerError), null, false);
            }

            var errors = await ValidateCreateAsync(request);

            if (errors.Count > 0)
            {
                return (TenantHierarchyResult.Failure(errors.Values.First()), null, false);
            }

            var (result, entry) = await CreateLockedAsync(request, null);

            return (result, entry, result.Succeeded);
        }
    }

    // Links the entry to the tenant that was written for it, or takes the entry away when there is none. The caller holds
    // the creation lock. The lock on the child tenant is taken after it here, the other way round than a retry or a
    // change of the address does: those take the creation lock only for an entry that names its tenant or that failed, which
    // this one never does.
    private async Task<TenantHierarchyResult> LinkInterruptedAsync(ChildTenantEntry entry)
    {
        var entryId = entry.EntryId;
        (var locker, var locked) = await LockChildAsync(entryId);

        if (!locked)
        {
            return ChildBusy();
        }

        await using (locker)
        {
            entry = await _entryStore.ReloadAsync(entryId);

            // Somebody took the entry away in the meantime.
            if (entry is null)
            {
                return TenantHierarchyResult.Success;
            }

            var result = await _broker.LinkChildAsync(entryId) switch
            {
                ChildTenantLinkResult.Linked => TenantHierarchyResult.Success,
                ChildTenantLinkResult.Missing => await RemoveNowAsync(entry, isDiscard: true),
                _ => ChangedByPlatform(),
            };

            await _entryStore.SaveChangesAsync();

            return result;
        }
    }

    // The child tenant an earlier run of the same request created. The key still finds it after a person changed its
    // address; the address finds it only for the same owner, so a request never takes over someone else's child tenant.
    private async Task<ChildTenantEntry> FindRequestedAsync(CreateChildTenantRequest request)
    {
        if (await _entryStore.FindByCreationKeyAsync(request.CreationKey) is { } byKey)
        {
            return byKey;
        }

        if (request.Owner.IsEmpty)
        {
            return null;
        }

        var bySlug = await _entryStore.FindBySlugAsync(request.Slug?.Trim().ToLowerInvariant());

        return bySlug is not null && OwnerReference.AreSame(bySlug.Owner, request.Owner) ? bySlug : null;
    }

    // Brings an existing entry to a finished setup. A null result means that the entry was replaced by another one.
    private async Task<(TenantHierarchyResult Result, ChildTenantEntry Entry, bool IsRecreated)> EnsureSetupAsync(string entryId)
    {
        (var locker, var locked) = await LockChildAsync(entryId);

        if (!locked)
        {
            return (ChildBusy(), await _entryStore.FindByEntryIdAsync(entryId), false);
        }

        await using (locker)
        {
            var entry = await _entryStore.ReloadAsync(entryId);

            if (entry is null)
            {
                return (null, null, false);
            }

            // A site that runs while its setup account is open is finished first. Nothing about it is repeated.
            if (entry.IsSetupAccountOpen &&
                entry.Status is ChildTenantStatus.Ready or ChildTenantStatus.Failed &&
                await _broker.RefreshChildAsync(entryId) is { IsSetupUnfinished: true })
            {
                var finished = await SetupLockedAsync(entryId);

                return (finished, await _entryStore.FindByEntryIdAsync(entryId), false);
            }

            if (entry.Status == ChildTenantStatus.Failed)
            {
                var (retry, _) = await RetryLockedAsync(entry);
                await _entryStore.SaveChangesAsync();

                return retry.Succeeded
                    ? (null, null, true)
                    : (retry, await _entryStore.FindByEntryIdAsync(entryId), false);
            }

            var info = await _broker.RefreshChildAsync(entryId);

            if (info is null || info.State == ChildTenantRuntimeState.ChangedByPlatform)
            {
                return (ChangedByPlatform(), entry, false);
            }

            switch (entry.Status)
            {
                case ChildTenantStatus.Ready:
                    return (TenantHierarchyResult.Success, entry, false);

                case ChildTenantStatus.Provisioning when info.State == ChildTenantRuntimeState.Initializing:
                    return (ChildBusy(), entry, false);

                // A setup that never ran, or one that was interrupted after the tenant started, which is finished.
                case ChildTenantStatus.Provisioning:
                    var setup = await SetupLockedAsync(entryId);

                    return (setup, await _entryStore.FindByEntryIdAsync(entryId), false);

                default:
                    return (TenantHierarchyResult.Failure(S["The {0} at this address is being removed. Restore it, or use another address.", _labelsProvider.GetLabels().ChildLower]), entry, false);
            }
        }
    }

    private async Task<ChildDatabaseProvisioningResult> ProvisionDatabaseAsync(ChildTenantEntry entry, ParentTenantPolicy policy)
    {
        var result = await _databaseProvisioning.ProvisionAsync(entry.TenantName, policy.DatabaseStrategy, policy.DatabasePool);

        if (!result.Succeeded)
        {
            _logger.LogError(
                "The database of the new child tenant of parent tenant '{ParentTenant}' could not be prepared: {Error}",
                _shellSettings.Name,
                result.Error);

            return ChildDatabaseProvisioningResult.Failed(S["The database for the new {0} could not be prepared. Ask the platform administrator to check the database settings.", _labelsProvider.GetLabels().ChildLower]);
        }

        return result;
    }

    private Task DeprovisionDatabaseAsync(ChildTenantEntry entry)
        => _databaseProvisioning.DeprovisionAsync(entry.TenantName, entry.DatabaseStrategy, entry.DatabasePool, entry.ProvisionedResource);
}
