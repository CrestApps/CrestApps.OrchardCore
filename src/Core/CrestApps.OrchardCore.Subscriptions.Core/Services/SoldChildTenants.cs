using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// The sites a parent tenant sells: its child tenants. Everything goes through <see cref="IChildTenantProvisioner"/>, so the
/// parent's policy applies, and a job finds its own child tenant by the checkout it was bought with, whatever an earlier attempt
/// could still record.
/// </summary>
public sealed class SoldChildTenants
{
    /// <summary>
    /// What a plan of a sold site names as the module that decides it.
    /// </summary>
    public const string PlanManager = "Subscriptions";

    private static readonly HierarchyActor _actor = new(null, "Subscriptions");

    private readonly IChildTenantProvisioner _provisioner;
    private readonly bool _isDefault;

    /// <summary>
    /// Initializes a new instance of the <see cref="SoldChildTenants"/> class.
    /// </summary>
    /// <param name="provisioners">The child tenants of this tenant. There is none outside a parent tenant.</param>
    /// <param name="shellSettings">The settings of this tenant.</param>
    public SoldChildTenants(IEnumerable<IChildTenantProvisioner> provisioners, ShellSettings shellSettings)
    {
        _provisioner = provisioners.FirstOrDefault();
        _isDefault = shellSettings.IsDefaultShell();
    }

    /// <summary>
    /// Gets a value indicating whether the sites this tenant sells are its child tenants.
    /// </summary>
    public bool IsAvailable => _provisioner is not null && !_isDefault;

    /// <summary>
    /// Gets a value indicating whether this tenant can sell sites: the Default tenant and a parent tenant can.
    /// </summary>
    public bool CanSell => _isDefault || IsAvailable;

    /// <summary>
    /// Returns the setup recipes the parent's policy allows.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    public Task<IReadOnlyList<string>> GetRecipeNamesAsync(CancellationToken cancellationToken = default)
        => _provisioner.GetRecipeNamesAsync(cancellationToken);

    /// <summary>
    /// Returns the feature profiles the parent's policy allows.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    public Task<IReadOnlyList<TenantFeatureProfile>> GetFeatureProfilesAsync(CancellationToken cancellationToken = default)
        => _provisioner.GetFeatureProfilesAsync(cancellationToken);

    /// <summary>
    /// Returns the full address a site would have.
    /// </summary>
    /// <param name="slug">The first part of the address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<string> GetAddressAsync(string slug, CancellationToken cancellationToken = default)
        => (await _provisioner.CheckAsync(new CreateChildTenantRequest { DisplayName = slug, Slug = slug }, cancellationToken)).Address;

    /// <summary>
    /// Checks what a buyer asks for.
    /// </summary>
    /// <param name="request">The request, whose tenant name is the first part of the address.</param>
    /// <param name="openJobs">The sites bought and not built yet, which hold their addresses.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<IReadOnlyList<TenantPurchaseError>> ValidateAsync(TenantPurchaseRequest request, IEnumerable<TenantProvisioningJob> openJobs, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        const string field = nameof(TenantPurchaseRequest.TenantName);

        if (!CanSell)
        {
            return [new TenantPurchaseError(field, TenantPurchaseErrorCode.RecipeNotAllowed, request.RecipeName)];
        }

        var slug = request.TenantName?.Trim();

        if (string.IsNullOrEmpty(slug))
        {
            return [new TenantPurchaseError(field, TenantPurchaseErrorCode.NameRequired, null)];
        }

        if (openJobs.Any(job => string.Equals(job.TenantName, slug, StringComparison.OrdinalIgnoreCase)))
        {
            return [new TenantPurchaseError(field, TenantPurchaseErrorCode.NameTaken, slug)];
        }

        var check = await _provisioner.CheckAsync(
            new CreateChildTenantRequest
            {
                DisplayName = slug,
                Slug = slug,
                RecipeName = request.RecipeName,
                Plan = new ChildTenantPlan { FeatureProfile = request.FeatureProfile },
            },
            cancellationToken);

        return [.. check.Errors.Select(error => error.Key switch
        {
            nameof(CreateChildTenantRequest.RecipeName) => new TenantPurchaseError(nameof(TenantPurchaseRequest.RecipeName), TenantPurchaseErrorCode.RecipeNotAllowed, request.RecipeName),
            nameof(ChildTenantPlan.FeatureProfile) => new TenantPurchaseError(nameof(TenantPurchaseRequest.FeatureProfile), TenantPurchaseErrorCode.FeatureProfileNotFound, request.FeatureProfile),
            nameof(ParentTenantPolicy.MaxChildren) => new TenantPurchaseError(field, TenantPurchaseErrorCode.StoreFull, null),
            _ => new TenantPurchaseError(field, TenantPurchaseErrorCode.AddressRefused, error.Value),
        })];
    }

    /// <summary>
    /// Returns the child tenant of a job, or <see langword="null"/> when there is none.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<ChildTenantInfo> FindAsync(TenantProvisioningJob job, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);

        return !string.IsNullOrEmpty(job.CheckoutSessionId) && await _provisioner.FindByCreationKeyAsync(GetCreationKey(job), cancellationToken) is { } created
            ? created

            // Until it is created, a job has the address the buyer chose where the name of its tenant goes.
            : job.Status == TenantProvisioningStatus.Succeeded ? await _provisioner.FindByTenantNameAsync(job.TenantName, cancellationToken) : null;
    }

    /// <summary>
    /// Creates the site of a job and invites its administrator, or finishes what an earlier attempt began.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="plan">The plan the site runs on.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why it was not done, or a <see langword="null"/> error when it was, and what becomes of the job.</returns>
    internal async Task<(string Error, ProvisioningNext Next)> BuildAsync(TenantProvisioningJob job, ChildTenantPlan plan, CancellationToken cancellationToken)
    {
        var created = await _provisioner.EnsureCreatedAsync(
            new CreateChildTenantRequest
            {
                DisplayName = string.IsNullOrWhiteSpace(job.TenantTitle) ? job.TenantName : job.TenantTitle,
                Slug = job.TenantName,
                RecipeName = job.RecipeName,
                CreationKey = GetCreationKey(job),
                Owner = string.IsNullOrEmpty(job.SubscriptionId) ? default : new RecordRef(SubscriptionConstants.RecordKind, job.SubscriptionId),
                Plan = plan,
            },
            _actor,
            cancellationToken);

        if (!created.Result.Succeeded)
        {
            // Without a registry entry nothing was begun: the address is taken, or the policy refuses the site, and only a person
            // can change that.
            return (created.Result.Error, created.Entry is null && !created.Result.IsBusy ? ProvisioningNext.WaitForPerson : ProvisioningNext.Retry);
        }

        var invited = await _provisioner.EnsureAdministratorInvitedAsync(
            created.Entry.EntryId,
            new ChildAdministratorRequest(job.AdminEmail, job.AdminName),
            _actor,
            cancellationToken);

        return invited.Succeeded
            ? (null, ProvisioningNext.Retry)
            : ($"The site was created, but its administrator could not be invited: {invited.Error} Send the invitation under 'Child tenants'. Once the job is abandoned, use 'Mark as created'.", ProvisioningNext.SiteExists);
    }

    /// <summary>
    /// Describes what a plan allows the site that is sold with it.
    /// </summary>
    /// <param name="plan">The plan as a content item.</param>
    /// <returns>The plan as the child tenant gets it.</returns>
    public static ChildTenantPlan CreatePlan(ContentItem plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        plan.TryGet<TenantOnboardingPart>(out var onboarding);

        return new ChildTenantPlan
        {
            PlanId = plan.ContentItemId,
            PlanVersionId = plan.ContentItemVersionId,
            Name = plan.DisplayText,
            FeatureProfile = string.IsNullOrWhiteSpace(onboarding?.FeatureProfile) ? null : onboarding.FeatureProfile,
            Limits = new Dictionary<string, long>(onboarding?.Limits ?? [], StringComparer.OrdinalIgnoreCase),
            ManagedBy = PlanManager,
        };
    }

    /// <summary>
    /// Gives a site the features and limits of the plan its subscriber changed to. Nothing on the site is removed: a lower
    /// limit only stops it from growing.
    /// </summary>
    /// <param name="child">The site.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the site has the plan.</returns>
    public async Task SetPlanAsync(ChildTenantInfo child, ChildTenantPlan plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(child);
        ArgumentNullException.ThrowIfNull(plan);

        var changes = await _provisioner.EnsurePlanAsync(new ChildTenantTarget(child.Entry.EntryId, default), plan, _actor, cancellationToken);

        if (!changes.Succeeded)
        {
            throw new InvalidOperationException($"The site '{child.Entry.TenantName}' could not get the plan '{plan.Name}': {changes.GetError()}");
        }
    }

    /// <summary>
    /// Returns what a site uses of what its plan counts.
    /// </summary>
    /// <param name="child">The site.</param>
    /// <param name="amounts">Limits to write as people read them.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What is used.</returns>
    public Task<IReadOnlyList<ChildTenantUsage>> GetUsageAsync(ChildTenantInfo child, IReadOnlyCollection<KeyValuePair<string, long>> amounts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(child);

        return _provisioner.GetUsageAsync(child.Entry.EntryId, amounts, cancellationToken);
    }

    /// <summary>
    /// Makes the state of a sold site follow its subscription. A site that a person suspended stays suspended.
    /// </summary>
    /// <param name="child">The child tenant.</param>
    /// <param name="isRunning">Whether the site is to run.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when it stays as it is because a person suspended it.</returns>
    public async Task<bool> SetStateAsync(ChildTenantInfo child, bool isRunning, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(child);

        var target = new ChildTenantTarget(child.Entry.EntryId, default);

        if (isRunning && child.State == ChildTenantRuntimeState.Suspended && !IsSuspendedByBilling(child))
        {
            return false;
        }

        var changes = isRunning
            ? await _provisioner.EnsureResumedAsync(target, _actor, cancellationToken: cancellationToken)
            : await _provisioner.EnsureSuspendedAsync(target, _actor, "The subscription is not paid or has ended.", cancellationToken);

        return changes.Succeeded
            ? true
            : throw new InvalidOperationException($"The site '{child.Entry.TenantName}' could not be {(isRunning ? "resumed" : "suspended")}: {changes.GetError()}");
    }

    /// <summary>
    /// Whether a site is suspended, and not by a person.
    /// </summary>
    /// <param name="child">The child tenant, or <see langword="null"/>.</param>
    public static bool IsSuspendedByBilling(ChildTenantInfo child)
        => child?.State == ChildTenantRuntimeState.Suspended && child.Suspension?.CanBeLiftedByAutomation == true;

    /// <summary>
    /// Returns how far the child tenant of a job is.
    /// </summary>
    /// <param name="child">The child tenant, or <see langword="null"/>.</param>
    internal static SoldSiteState Inspect(ChildTenantInfo child)
    {
        if (child is not { HasSite: true, IsSetupUnfinished: false, Entry.Status: ChildTenantStatus.Ready })
        {
            return SoldSiteState.NotSetUp;
        }

        return child.Entry.Administrator is { IsSent: true } or { AcceptedUtc: not null }
            ? SoldSiteState.CreatedByJob
            : SoldSiteState.NotInvited;
    }

    private static string GetCreationKey(TenantProvisioningJob job)
        => $"Checkout:{job.CheckoutSessionId}";
}
