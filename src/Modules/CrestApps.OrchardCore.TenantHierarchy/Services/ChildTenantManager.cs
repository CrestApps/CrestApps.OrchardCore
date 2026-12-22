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

/// <summary>
/// Manages the child tenants of the current parent tenant: it validates requests against the parent policy, keeps the
/// registry and the activity log, and calls the broker for everything that touches a child tenant.
/// </summary>
public sealed class ChildTenantManager
{
    private const int MaxDisplayNameLength = 100;
    private const int MaxDescriptionLength = 500;

    // The creation lock covers the database of the new child tenant and, for a retry, the removal of the failed one.
    private static readonly TimeSpan _creationLockWait = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _creationLockExpiration = TimeSpan.FromMinutes(15);

    // A setup runs a recipe, which can take minutes. A person is told that the child tenant is busy after a few seconds. An
    // automation, and the setup itself, waits for as long as a setup normally takes.
    private static readonly TimeSpan _personLockWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _automationLockWait = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan _childLockExpiration = TimeSpan.FromMinutes(30);

    // The maintenance leaves what another run works on to that run.
    private static readonly TimeSpan _maintenanceLockWait = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _interruptedAfter = TimeSpan.FromMinutes(15);

    // Finding the entry, creating a failed one again and setting that one up.
    private const int MaxEnsureAttempts = 3;

    private readonly ITenantHierarchyBroker _broker;
    private readonly ChildTenantEntryStore _entryStore;
    private readonly AccessGrantStore _grantStore;
    private readonly DelegatedAccessSessionStore _sessionStore;
    private readonly HierarchyAuditLog _auditLog;
    private readonly ChildDatabaseProvisioning _databaseProvisioning;
    private readonly TenantHierarchyOptions _options;
    private readonly IDistributedLock _distributedLock;
    private readonly ShellSettings _shellSettings;
    private readonly IServiceProvider _serviceProvider;
    private readonly HierarchyLabelsProvider _labelsProvider;
    private readonly ChildTenantOwnerService _ownerService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    // Who the current operation is recorded for, when it isn't the user of the request.
    private HierarchyActor _actor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantManager"/> class.
    /// </summary>
    /// <param name="broker">The tenant hierarchy broker.</param>
    /// <param name="entryStore">The registry store.</param>
    /// <param name="grantStore">The access grant store.</param>
    /// <param name="sessionStore">The delegated access session store.</param>
    /// <param name="auditLog">The hierarchy activity log.</param>
    /// <param name="databaseProvisioning">The database provisioning service.</param>
    /// <param name="options">The tenant hierarchy options.</param>
    /// <param name="distributedLock">The distributed lock.</param>
    /// <param name="shellSettings">The settings of the parent tenant.</param>
    /// <param name="serviceProvider">The service provider.</param>
    /// <param name="labelsProvider">The labels provider.</param>
    /// <param name="ownerService">The service that checks the records child tenants belong to.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChildTenantManager(
        ITenantHierarchyBroker broker,
        ChildTenantEntryStore entryStore,
        AccessGrantStore grantStore,
        DelegatedAccessSessionStore sessionStore,
        HierarchyAuditLog auditLog,
        ChildDatabaseProvisioning databaseProvisioning,
        IOptions<TenantHierarchyOptions> options,
        IDistributedLock distributedLock,
        ShellSettings shellSettings,
        IServiceProvider serviceProvider,
        HierarchyLabelsProvider labelsProvider,
        ChildTenantOwnerService ownerService,
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        ILogger<ChildTenantManager> logger,
        IStringLocalizer<ChildTenantManager> stringLocalizer)
    {
        _broker = broker;
        _entryStore = entryStore;
        _grantStore = grantStore;
        _sessionStore = sessionStore;
        _auditLog = auditLog;
        _databaseProvisioning = databaseProvisioning;
        _options = options.Value;
        _distributedLock = distributedLock;
        _shellSettings = shellSettings;
        _serviceProvider = serviceProvider;
        _labelsProvider = labelsProvider;
        _ownerService = ownerService;
        _httpContextAccessor = httpContextAccessor;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets a value indicating whether the host-level guards of <c>AddTenantHierarchy()</c> are installed. Without
    /// them, no child tenant may be created.
    /// </summary>
    public bool IsHostGuardInstalled => _serviceProvider.GetService<TenantHierarchyHostMarker>() is not null;

    /// <summary>
    /// Runs an operation that is recorded for the given actor, such as a workflow, instead of the user whose request it
    /// happens to run in.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="actor">The actor.</param>
    /// <param name="operation">The operation.</param>
    public async Task<T> RunAsAsync<T>(HierarchyActor actor, Func<Task<T>> operation)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(operation);

        var previous = _actor;
        _actor = actor;

        try
        {
            return await operation();
        }
        finally
        {
            _actor = previous;
        }
    }

    /// <summary>
    /// Returns the policy of the current parent tenant.
    /// </summary>
    public ParentTenantPolicy GetPolicy()
        => _shellSettings.GetParentPolicy();

    /// <summary>
    /// Returns the host pattern of child tenants: the one of the policy, or <c>{business}.{parent host}</c>.
    /// </summary>
    public string GetHostPattern()
    {
        var pattern = GetPolicy().ChildHostPattern;

        if (!string.IsNullOrWhiteSpace(pattern))
        {
            return pattern.Trim();
        }

        var parentHost = _shellSettings.GetPrimaryHost();

        return string.IsNullOrEmpty(parentHost)
            ? null
            : TenantHierarchyNaming.GetDefaultHostPattern(parentHost);
    }

    /// <summary>
    /// Returns the setup recipes the policy allows.
    /// </summary>
    public async Task<IReadOnlyList<RecipeDescriptor>> GetAllowedRecipesAsync()
    {
        var setupService = _serviceProvider.GetRequiredService<ISetupService>();
        var allowed = GetPolicy().Recipes;
        var recipes = (await setupService.GetSetupRecipesAsync())
            .Where(recipe => !recipe.Tags?.Contains("hidden", StringComparer.OrdinalIgnoreCase) ?? true);

        if (allowed.Length > 0)
        {
            recipes = recipes.Where(recipe => allowed.Contains(recipe.Name, StringComparer.OrdinalIgnoreCase));
        }

        return recipes.OrderBy(recipe => recipe.DisplayName ?? recipe.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Validates a creation request against the parent policy and returns the errors by field name. An empty result
    /// means the request is valid.
    /// </summary>
    /// <param name="request">The creation request.</param>
    public async Task<IReadOnlyDictionary<string, string>> ValidateCreateAsync(CreateChildTenantRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = new Dictionary<string, string>(StringComparer.Ordinal);

        ValidateDisplayName(request.DisplayName, errors);
        ValidateDescription(request.Description, errors);
        await ValidateSlugAsync(request.Slug, null, errors);

        var recipes = await GetAllowedRecipesAsync();

        if (string.IsNullOrEmpty(request.RecipeName) ||
            !recipes.Any(recipe => string.Equals(recipe.Name, request.RecipeName, StringComparison.OrdinalIgnoreCase)))
        {
            errors[nameof(CreateChildTenantRequest.RecipeName)] = S["Select one of the available setup recipes."];
        }

        return errors;
    }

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
    /// Runs the setup of a child tenant after the current request ends.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    public static Task ScheduleSetup(string entryId)
    {
        return HttpBackgroundJob.ExecuteAfterEndOfRequestAsync("TenantHierarchy.SetupChild", async scope =>
        {
            var manager = scope.ServiceProvider.GetRequiredService<ChildTenantManager>();
            await manager.SetupAsync(entryId);
        });
    }

    /// <summary>
    /// Runs the setup of a child tenant now and records the outcome. A child tenant another run set up in the meantime
    /// is left alone.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    public Task<TenantHierarchyResult> SetupAsync(string entryId)
        => WithChildAsync(
            entryId,
            info => info.Entry.Status switch
            {
                ChildTenantStatus.Ready => Task.FromResult(TenantHierarchyResult.Success),
                ChildTenantStatus.PendingRemoval or ChildTenantStatus.Removing => Task.FromResult(BeingRemoved()),
                _ => SetupLockedAsync(entryId),
            },
            _automationLockWait,
            finishSetup: false);

    // Runs the setup and saves its outcome before the lock on the child tenant, which the caller holds, is released.
    private async Task<TenantHierarchyResult> SetupLockedAsync(string entryId)
    {
        var hadFailed = (await _entryStore.FindByEntryIdAsync(entryId))?.Status == ChildTenantStatus.Failed;
        var result = await _broker.SetupChildAsync(entryId);

        await _entryStore.SaveChangesAsync();

        var entry = await _entryStore.FindByEntryIdAsync(entryId);

        // A setup that is not finished yet did not fail: it is tried again. One that had failed before is not recorded twice.
        if (entry is not null && (result.Succeeded || (entry.Status == ChildTenantStatus.Failed && !hadFailed)))
        {
            await RecordAsync(
                result.Succeeded ? HierarchyAuditEventNames.SetupSucceeded : HierarchyAuditEventNames.SetupFailed,
                entry,
                result.Error);
            await _entryStore.SaveChangesAsync();
        }

        return result;
    }

    /// <summary>
    /// Changes the display name, slug and description of a child tenant. A new slug changes its host.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="displayName">The display name.</param>
    /// <param name="slug">The slug.</param>
    /// <param name="description">The description.</param>
    public async Task<(TenantHierarchyResult Result, IReadOnlyDictionary<string, string> Errors)> UpdateAsync(
        string entryId,
        string displayName,
        string slug,
        string description)
    {
        var errors = new Dictionary<string, string>(StringComparer.Ordinal);
        var result = await WithChildAsync(entryId, info => UpdateLockedAsync(info, displayName, slug, description, errors));

        return (result, errors);
    }

    private async Task<TenantHierarchyResult> UpdateLockedAsync(
        ChildTenantInfo info,
        string displayName,
        string slug,
        string description,
        Dictionary<string, string> errors)
    {
        if (GetChangeRefusal(info) is { } refusal)
        {
            return refusal;
        }

        var entry = info.Entry;
        slug = slug?.Trim().ToLowerInvariant();

        if (string.Equals(slug, entry.Slug, StringComparison.Ordinal))
        {
            return await SaveChangesAsync(entry, displayName, slug, description, errors);
        }

        // A creation that runs at the same time must not take the new address between the check and the save. As for a
        // retry, the lock on the child tenant is taken before the creation lock.
        var entryId = entry.EntryId;
        (var locker, var locked) = await LockCreationAsync();

        if (!locked)
        {
            return CreationBusy();
        }

        await using (locker)
        {
            // Taking the lock saved the session, which lets go of the entry.
            entry = await _entryStore.FindByEntryIdAsync(entryId);
            await ValidateSlugAsync(slug, entry, errors);

            return await SaveChangesAsync(entry, displayName, slug, description, errors);
        }
    }

    private async Task<TenantHierarchyResult> SaveChangesAsync(
        ChildTenantEntry entry,
        string displayName,
        string slug,
        string description,
        Dictionary<string, string> errors)
    {
        ValidateDisplayName(displayName, errors);
        ValidateDescription(description, errors);

        if (errors.Count > 0)
        {
            return TenantHierarchyResult.Failure(errors.Values.First());
        }

        var previousHost = entry.Host;
        entry.DisplayName = displayName.Trim();
        entry.Description = description?.Trim();
        entry.Slug = slug;
        entry.Host = TenantHierarchyNaming.BuildHost(GetHostPattern(), slug);

        await _entryStore.SaveAsync(entry);
        await _entryStore.SaveChangesAsync();

        var result = await _broker.UpdateChildSettingsAsync(entry.EntryId);

        if (result.Succeeded)
        {
            await RecordAsync(
                HierarchyAuditEventNames.Edited,
                entry,
                previousHost == entry.Host ? null : $"{previousHost} → {entry.Host}");
        }

        return result;
    }

    /// <summary>
    /// Changes the record a child tenant belongs to.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="owner">The record, or an empty reference when the child tenant belongs to no record.</param>
    public Task<TenantHierarchyResult> SetOwnerAsync(string entryId, RecordRef owner)
        => WithChildAsync(entryId, info => SetOwnerLockedAsync(info.Entry, _ownerService.Normalize(owner)));

    private async Task<TenantHierarchyResult> SetOwnerLockedAsync(ChildTenantEntry entry, RecordRef owner)
    {
        if (OwnerReference.AreSame(entry.Owner, owner))
        {
            return TenantHierarchyResult.Success;
        }

        if (await _ownerService.ValidateAsync(owner) is { } error)
        {
            return TenantHierarchyResult.Failure(error);
        }

        var previous = entry.Owner;
        entry.Owner = owner;
        await _entryStore.SaveAsync(entry);
        await RecordAsync(HierarchyAuditEventNames.Edited, entry, S["Owner: {0} → {1}", Describe(previous), Describe(owner)]);

        return TenantHierarchyResult.Success;

        string Describe(RecordRef record)
            => record.IsEmpty ? S["none"] : record.ToString();
    }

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
    public Task<TenantHierarchyResult> SuspendAsync(string entryId, string reason = null)
        => WithChildAsync(entryId, info => SuspendLockedAsync(info, reason), finishSetup: false);

    private async Task<TenantHierarchyResult> SuspendLockedAsync(ChildTenantInfo info, string reason)
    {
        // A site that runs although its setup was not finished can be suspended: nobody works on it, because its lock is held.
        var isUnfinished = info.Entry.Status == ChildTenantStatus.Provisioning && info.State == ChildTenantRuntimeState.Running;

        if (!isUnfinished && GetChangeRefusal(info) is { } refusal)
        {
            return refusal;
        }

        var entryId = info.Entry.EntryId;
        var result = await _broker.SuspendChildAsync(entryId);

        if (!result.Succeeded || await _broker.GetChildAsync(entryId) is not { } suspended)
        {
            return result;
        }

        // Who suspended it is saved last, with the version of the settings that made it offline. Were the application to stop
        // before this, the child tenant would wait for a person, which is the safe side.
        var entry = suspended.Entry;
        entry.Suspension = new ChildTenantSuspension
        {
            IsByAutomation = _actor is not null,
            ByName = GetActor().UserName,
            Reason = ChildTenantSuspension.NormalizeReason(reason),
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

    /// <summary>
    /// Keeps the suspensions of child tenants valid whose settings the platform wrote again without changing who suspended
    /// them, such as for a new policy. A suspension counts only for the settings it was made with.
    /// </summary>
    /// <param name="versions">The versions of the settings before and after, by the tenant identifier of the child tenant.</param>
    /// <returns>The number of suspensions that were kept valid.</returns>
    public async Task<int> KeepSuspensionsAsync(IReadOnlyDictionary<string, (string Previous, string Current)> versions)
    {
        ArgumentNullException.ThrowIfNull(versions);

        var tenantIds = (await _entryStore.ListAsync())
            .Where(entry => !string.IsNullOrEmpty(entry.TenantId) && versions.ContainsKey(entry.TenantId))
            .ToDictionary(entry => entry.EntryId, entry => entry.TenantId, StringComparer.Ordinal);

        return await ForEachAsync(tenantIds.Keys, (manager, entryId) => manager.KeepSuspensionAsync(entryId, versions[tenantIds[entryId]]));
    }

    private async Task<bool> KeepSuspensionAsync(string entryId, (string Previous, string Current) versions)
    {
        var isKept = false;
        var result = await WithChildAsync(
            entryId,
            async info =>
            {
                if (info.Entry.Suspension is { } suspension && string.Equals(suspension.SettingsVersionId, versions.Previous, StringComparison.Ordinal))
                {
                    suspension.SettingsVersionId = versions.Current;
                    await _entryStore.SaveAsync(info.Entry);
                    isKept = true;
                }

                return TenantHierarchyResult.Success;
            },
            _automationLockWait,
            finishSetup: false);

        if (result.IsBusy)
        {
            _logger.LogWarning(
                "Child tenant '{ChildEntryId}' of parent tenant '{ParentTenant}' was busy while its policy changed. If a workflow suspended it, a person has to resume it.",
                entryId,
                _shellSettings.Name);
        }

        return isKept;
    }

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

    /// <summary>
    /// Removes a suspended child tenant, at once or after the grace period of the policy.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    public Task<TenantHierarchyResult> RemoveAsync(string entryId)
        => WithChildAsync(entryId, async info =>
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
                await EndSessionsOfChildAsync(entryId);
                await RecordAsync(HierarchyAuditEventNames.RemovalScheduled, info.Entry, info.Entry.RetainUntilUtc?.ToString("u"));

                return TenantHierarchyResult.Success;
            }

            return await RemoveNowAsync(info.Entry, isDiscard: false);
        });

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

            return await CreateLockedAsync(
                new CreateChildTenantRequest
                {
                    DisplayName = entry.DisplayName,
                    Slug = entry.Slug,
                    Description = entry.Description,
                    RecipeName = entry.RecipeName,
                    Owner = entry.Owner,
                    CreationKey = entry.CreationKey,
                },
                entry);
        }
    }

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

    /// <summary>
    /// Ends the setups and removals that were interrupted, for example because the application stopped. A setup whose
    /// tenant runs already is finished, one that did not get that far is marked as failed, so a person or a workflow can
    /// retry it, and a removal is carried out.
    /// </summary>
    /// <returns>The number of child tenants that were changed.</returns>
    public async Task<int> ContinueInterruptedAsync()
        => await ForEachAsync(
            (await _entryStore.ListUnfinishedAsync(_clock.UtcNow - _interruptedAfter))
                .Concat(await _entryStore.ListWithOpenSetupAccountAsync())
                .Select(entry => entry.EntryId)
                .Distinct(StringComparer.Ordinal),
            static (manager, entryId) => manager.ContinueInterruptedAsync(entryId));

    private async Task<bool> ContinueInterruptedAsync(string entryId)
    {
        var isEnded = false;

        await WithChildAsync(
            entryId,
            async info =>
            {
                // The account of a site that runs is turned off first, also when the site is being removed.
                if (info.State == ChildTenantRuntimeState.Running && info.Entry.IsSetupAccountOpen)
                {
                    var finished = await SetupLockedAsync(entryId);
                    isEnded = finished.Succeeded;

                    // An interrupted removal ends below, also when the account could not be turned off, so a person can act.
                    if (info.Entry.Status != ChildTenantStatus.Removing)
                    {
                        return finished;
                    }

                    if (await _broker.RefreshChildAsync(entryId) is not { } current)
                    {
                        return NotFound();
                    }

                    info = current;
                }

                if (info.Entry.Status == ChildTenantStatus.Removing)
                {
                    var removal = await RemoveNowAsync(info.Entry, isDiscard: false);
                    isEnded = removal.Succeeded;

                    return removal;
                }

                if (info.Entry.Status != ChildTenantStatus.Provisioning || info.State == ChildTenantRuntimeState.Initializing)
                {
                    return ChildBusy();
                }

                if (info.State == ChildTenantRuntimeState.ChangedByPlatform)
                {
                    var link = await _broker.LinkChildAsync(entryId);

                    if (link == ChildTenantLinkResult.Refused)
                    {
                        // The tenant exists and is not this parent's any more. A person takes the entry off the list.
                        return ChangedByPlatform();
                    }

                    if (link == ChildTenantLinkResult.Linked)
                    {
                        await _entryStore.SaveChangesAsync();

                        if (await _broker.RefreshChildAsync(entryId) is not { } linked)
                        {
                            return NotFound();
                        }

                        info = linked;
                    }
                }

                if (info.HasSite)
                {
                    // The tenant started, so its site exists, whether it runs or is suspended now. The setup is finished, never
                    // given up.
                    var setup = await SetupLockedAsync(entryId);
                    isEnded = setup.Succeeded;

                    return setup;
                }

                if (info.State == ChildTenantRuntimeState.Initializing)
                {
                    return ChildBusy();
                }

                isEnded = true;

                return await FailInterruptedAsync(info.Entry);
            },
            _maintenanceLockWait,
            finishSetup: false);

        return isEnded;
    }

    // Runs one step for each entry, in a scope of its own, so one that fails leaves the others alone. Returns for how many the
    // step was carried out.
    private async Task<int> ForEachAsync(IEnumerable<string> ids, Func<ChildTenantManager, string, Task<bool>> run)
    {
        var count = 0;
        var entryIds = ids.ToList();

        // The list is read, so its transaction ends before the scopes below write.
        await _entryStore.SaveChangesAsync();

        foreach (var entryId in entryIds)
        {
            try
            {
                var isDone = false;

                if (ShellScope.Current is null)
                {
                    isDone = await run(this, entryId);
                }
                else
                {
                    await ShellScope.UsingChildScopeAsync(async scope => isDone = await run(scope.ServiceProvider.GetRequiredService<ChildTenantManager>(), entryId));
                }

                if (isDone)
                {
                    count++;
                }
            }
            catch (Exception ex) when (!ex.IsFatal())
            {
                _logger.LogError(
                    "The maintenance of child tenant '{ChildEntryId}' of parent tenant '{ParentTenant}' failed: {Error}",
                    entryId,
                    _shellSettings.Name,
                    SecretRedactor.Describe(ex, null));
            }
        }

        return count;
    }

    private async Task<TenantHierarchyResult> FailInterruptedAsync(ChildTenantEntry entry)
    {
        entry.IsSetupAccountOpen = false;
        entry.Status = ChildTenantStatus.Failed;
        entry.Error = S["The setup was interrupted before it finished. Retry it."];
        await _entryStore.SaveAsync(entry);
        await RecordAsync(HierarchyAuditEventNames.SetupFailed, entry, entry.Error);

        return TenantHierarchyResult.Failure(entry.Error);
    }

    /// <summary>
    /// Enables or disables features in a child tenant and records each change.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="featureIds">The feature identifiers.</param>
    /// <param name="enable"><see langword="true"/> to enable, <see langword="false"/> to disable.</param>
    public Task<TenantHierarchyResult> SetFeaturesAsync(string entryId, IEnumerable<string> featureIds, bool enable)
    {
        ArgumentNullException.ThrowIfNull(featureIds);

        var ids = featureIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();

        return WithChildAsync(entryId, async info =>
        {
            if (GetChangeRefusal(info) is { } refusal)
            {
                return refusal;
            }

            var result = await _broker.SetChildFeaturesAsync(entryId, ids, enable);

            if (result.Succeeded)
            {
                await RecordAsync(
                    enable ? HierarchyAuditEventNames.FeatureEnabled : HierarchyAuditEventNames.FeatureDisabled,
                    info.Entry,
                    string.Join(", ", ids));
            }

            return result;
        });
    }

    /// <summary>
    /// Records an event in the hierarchy activity log for the current user.
    /// </summary>
    /// <param name="name">The event name.</param>
    /// <param name="entry">The child tenant the event is about, or <see langword="null"/>.</param>
    /// <param name="details">The details.</param>
    public Task RecordAsync(string name, ChildTenantEntry entry, string details)
    {
        var actor = GetActor();

        return _auditLog.RecordAsync(new HierarchyAuditEvent
        {
            Name = name,
            ChildEntryId = entry?.EntryId,
            ChildDisplayName = entry?.DisplayName,
            UserId = actor.UserId,
            UserName = actor.UserName,
            IpAddress = actor.IpAddress,
            Details = details,
        });
    }

    private TenantHierarchyResult GetCreationRefusal()
        => _shellSettings.IsParentTenant() && IsHostGuardInstalled
            ? null
            : TenantHierarchyResult.Failure(S["This tenant cannot create {0}. Ask the platform administrator to finish the setup of the tenant hierarchy.", _labelsProvider.GetLabels().ChildrenLower]);

    // An entry that does not name its tenant yet has the same state, because its creation is running or was interrupted.
    private static bool IsChangedByPlatform(ChildTenantInfo info)
        => info.State == ChildTenantRuntimeState.ChangedByPlatform &&
            info.Entry.Status != ChildTenantStatus.Removing &&
            !string.IsNullOrEmpty(info.Entry.TenantId);

    // Why nothing can be changed in a child tenant right now, or null. The caller holds the lock on the child tenant.
    private TenantHierarchyResult GetChangeRefusal(ChildTenantInfo info)
        => info switch
        {
            { Entry.Status: ChildTenantStatus.Removing } => BeingRemoved(),
            { Entry.Status: ChildTenantStatus.Provisioning, Entry.TenantId: null or "" } => ChildBusy(),
            { State: ChildTenantRuntimeState.ChangedByPlatform } => NotFound(),
            { Entry.Status: ChildTenantStatus.Provisioning } or { State: ChildTenantRuntimeState.Initializing } => ChildBusy(),
            _ => null,
        };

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

    /// <summary>
    /// Runs a change of one child tenant while no other one runs. The entry and the live state are read once the lock is
    /// held, and what the change saves is committed before the lock is released.
    /// </summary>
    private async Task<TenantHierarchyResult> WithChildAsync(
        string entryId,
        Func<ChildTenantInfo, Task<TenantHierarchyResult>> change,
        TimeSpan? wait = null,
        bool finishSetup = true)
    {
        (var locker, var locked) = await LockChildAsync(entryId, wait);

        if (!locked)
        {
            return ChildBusy();
        }

        await using (locker)
        {
            if (await _entryStore.ReloadAsync(entryId) is null || await _broker.RefreshChildAsync(entryId) is not { } info)
            {
                return NotFound();
            }

            // Nobody suspended a child tenant that runs, whatever an earlier record says.
            if (info.State == ChildTenantRuntimeState.Running && info.Entry.Suspension is not null)
            {
                info.Entry.Suspension = null;
                await _entryStore.SaveAsync(info.Entry);
            }

            // The lock is held, so nobody else finishes the setup of a site that exists already.
            if (finishSetup && info.IsSetupUnfinished)
            {
                var setup = await SetupLockedAsync(entryId);

                if (!setup.Succeeded)
                {
                    return setup;
                }

                if (await _broker.RefreshChildAsync(entryId) is not { } finished)
                {
                    return NotFound();
                }

                info = finished;
            }

            var result = await change(info);
            await _entryStore.SaveChangesAsync();

            return result;
        }
    }

    private Task<(ILocker locker, bool locked)> LockCreationAsync()
        => LockAsync($"TenantHierarchy:Create:{_shellSettings.TenantId}", _actor is null ? _creationLockWait : _automationLockWait, _creationLockExpiration);

    // Every change of one child tenant waits for the one before it. Entry identifiers are unique across parents.
    private Task<(ILocker locker, bool locked)> LockChildAsync(string entryId, TimeSpan? wait = null)
        => LockAsync($"TenantHierarchy:Child:{entryId}", wait ?? (_actor is null ? _personLockWait : _automationLockWait), _childLockExpiration);

    // A workflow saves its state in the same session. Waiting with that transaction open would block the writes of the
    // run that holds the lock on a database with a single writer, so what is pending is committed first.
    private async Task<(ILocker locker, bool locked)> LockAsync(string key, TimeSpan timeout, TimeSpan expiration)
    {
        await _entryStore.SaveChangesAsync();

        return await _distributedLock.TryAcquireLockAsync(key, timeout, expiration);
    }

    private TenantHierarchyResult CreationBusy()
        => TenantHierarchyResult.Busy(S["Another {0} is being created. Try again in a moment.", _labelsProvider.GetLabels().ChildLower]);

    private TenantHierarchyResult ChildBusy()
        => TenantHierarchyResult.Busy(S["The {0} is being set up, changed or removed right now. Try again in a moment.", _labelsProvider.GetLabels().ChildLower]);

    private TenantHierarchyResult ChangedByPlatform()
        => TenantHierarchyResult.Failure(S["The platform administrator removed this {0} or moved it to another owner.", _labelsProvider.GetLabels().ChildLower]);

    private TenantHierarchyResult BeingRemoved()
        => TenantHierarchyResult.Failure(S["The {0} is being removed.", _labelsProvider.GetLabels().ChildLower]);

    private TenantHierarchyResult SiteExists()
        => TenantHierarchyResult.Failure(S["The site of the {0} exists, so its setup can be neither repeated nor discarded. Suspend and resume the {0} to finish its setup, or suspend and remove it.", _labelsProvider.GetLabels().ChildLower]);

    private TenantHierarchyResult SuspendFirst()
        => TenantHierarchyResult.Failure(S["Suspend the {0} before you remove it.", _labelsProvider.GetLabels().ChildLower]);

    private TenantHierarchyResult RestoreFirst()
        => TenantHierarchyResult.Failure(S["Restore the {0} before you resume it.", _labelsProvider.GetLabels().ChildLower]);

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

    private void ValidateDisplayName(string displayName, Dictionary<string, string> errors)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            errors[nameof(CreateChildTenantRequest.DisplayName)] = S["The name is required."];
        }
        else if (displayName.Trim().Length > MaxDisplayNameLength)
        {
            errors[nameof(CreateChildTenantRequest.DisplayName)] = S["The name can have at most {0} characters.", MaxDisplayNameLength];
        }
    }

    private void ValidateDescription(string description, Dictionary<string, string> errors)
    {
        if (description?.Trim().Length > MaxDescriptionLength)
        {
            errors[nameof(CreateChildTenantRequest.Description)] = S["The description can have at most {0} characters.", MaxDescriptionLength];
        }
    }

    private async Task ValidateSlugAsync(string slug, ChildTenantEntry current, Dictionary<string, string> errors)
    {
        const string field = nameof(CreateChildTenantRequest.Slug);

        slug = slug?.Trim().ToLowerInvariant();

        var validation = TenantHierarchyNaming.ValidateSlug(slug, _options.ReservedSlugs);

        switch (validation)
        {
            case SlugValidationResult.Empty:
                errors[field] = S["The address is required."];
                return;
            case SlugValidationResult.TooShort:
                errors[field] = S["The address needs at least {0} characters.", TenantHierarchyNaming.MinSlugLength];
                return;
            case SlugValidationResult.TooLong:
                errors[field] = S["The address can have at most {0} characters.", TenantHierarchyNaming.MaxSlugLength];
                return;
            case SlugValidationResult.InvalidCharacters:
                errors[field] = S["Use only lowercase letters, digits and hyphens. The address cannot start or end with a hyphen."];
                return;
            case SlugValidationResult.Reserved:
                errors[field] = S["This address is reserved. Choose another one."];
                return;
        }

        var pattern = GetHostPattern();

        if (!TenantHierarchyNaming.IsValidHostPattern(pattern))
        {
            errors[field] = S["The address pattern of this tenant is not valid. Ask the platform administrator to check it."];

            return;
        }

        var existing = await _entryStore.FindBySlugAsync(slug);

        if (existing is not null && !string.Equals(existing.EntryId, current?.EntryId, StringComparison.Ordinal))
        {
            errors[field] = S["This address is already in use."];

            return;
        }

        var host = TenantHierarchyNaming.BuildHost(pattern, slug);

        // The tenant of the child tenant that asks may use the host. Another tenant may have taken it since.
        if (await _broker.IsHostInUseAsync(host, current?.EntryId))
        {
            errors[field] = S["This address is already in use."];
        }
    }

    private TenantHierarchyResult NotFound()
        => TenantHierarchyResult.Failure(S["The {0} was not found.", _labelsProvider.GetLabels().ChildLower]);

    private HierarchyActor GetActor()
    {
        if (_actor is not null)
        {
            return _actor;
        }

        var httpContext = _httpContextAccessor.HttpContext;
        var user = httpContext?.User;

        return new HierarchyActor(
            user?.FindFirstValue(ClaimTypes.NameIdentifier),
            user?.Identity?.Name,
            httpContext?.Connection.RemoteIpAddress?.ToString());
    }
}
