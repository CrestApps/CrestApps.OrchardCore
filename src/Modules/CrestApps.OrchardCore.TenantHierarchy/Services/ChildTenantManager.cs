using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Core;
using CrestApps.OrchardCore.TenantHierarchy.Core.Provisioning;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.AspNetCore.Hosting;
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
public sealed partial class ChildTenantManager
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

    private readonly ChildTenantActivityRecorder _activity;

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
    /// <param name="activity">The recorder of what happens to child tenants.</param>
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
        ChildTenantActivityRecorder activity,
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
        _activity = activity;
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
    /// Returns the address a child tenant with a slug answers on, or <see langword="null"/> when the slug or the pattern of
    /// the parent is not valid.
    /// </summary>
    /// <param name="slug">The slug.</param>
    public string GetAddress(string slug)
    {
        slug = slug?.Trim().ToLowerInvariant();

        var pattern = GetHostPattern();

        if (TenantHierarchyNaming.ValidateSlug(slug, _options.ReservedSlugs) != SlugValidationResult.Valid || !TenantHierarchyNaming.IsValidHostPattern(pattern))
        {
            return null;
        }

        var scheme = TenantHierarchyUrls.GetScheme(_options, _serviceProvider.GetRequiredService<IWebHostEnvironment>(), _httpContextAccessor.HttpContext?.Request);

        return $"{scheme}://{TenantHierarchyNaming.BuildHost(pattern, slug)}";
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

        if (await _broker.CheckPlanAsync(request.Plan) is { Succeeded: false } planRefusal)
        {
            errors[nameof(ChildTenantPlan.FeatureProfile)] = planRefusal.Error;
        }

        return errors;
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
        => _activity.RecordAsync(name, entry, details, GetActor());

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

    /// <summary>
    /// Runs a change of one child tenant while no other one runs. The entry and the live state are read once the lock is
    /// held, and what the change saves is committed before the lock is released.
    /// </summary>
    internal async Task<TenantHierarchyResult> WithChildAsync(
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
