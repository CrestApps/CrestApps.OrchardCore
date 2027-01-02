using System.Globalization;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Knows what a change of plan means for the site that was sold with it: the site stays, and its features and limits follow
/// the plan.
/// </summary>
public sealed class SoldSitePlanChangeRule : ISubscriptionPlanChangeRule
{
    private readonly SoldChildTenants _children;
    private readonly ITenantProvisioningJobStore _jobs;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SoldSitePlanChangeRule"/> class.
    /// </summary>
    /// <param name="children">The sites sold as child tenants.</param>
    /// <param name="jobs">The jobs that made them.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SoldSitePlanChangeRule(
        SoldChildTenants children,
        ITenantProvisioningJobStore jobs,
        IStringLocalizer<SoldSitePlanChangeRule> stringLocalizer)
    {
        _children = children;
        _jobs = jobs;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task<SubscriptionPlanChangeProblem> CheckAsync(Subscription subscription, ContentItem current, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        // The job that makes the site reads the plan it was bought with.
        return Task.FromResult(GetRecipe(current) is not null && FindSite(subscription) is null
            ? SubscriptionPlanChangeProblem.NotReady
            : SubscriptionPlanChangeProblem.None);
    }

    /// <inheritdoc/>
    public bool Allows(ContentItem current, ContentItem target)
        => string.Equals(GetRecipe(current), GetRecipe(target), StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<SubscriptionPlanChangeNote>> DescribeAsync(Subscription subscription, ContentItem current, ContentItem target, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(target);

        if (GetRecipe(target) is null || !_children.IsAvailable)
        {
            return [];
        }

        var site = FindSite(subscription) is { } entitlement ? await FindChildAsync(entitlement, cancellationToken) : null;
        var before = site?.Entry.Plan ?? (current is null ? new ChildTenantPlan() : SoldChildTenants.CreatePlan(current));
        var after = SoldChildTenants.CreatePlan(target);
        var usage = (site is null ? [] : await _children.GetUsageAsync(site, [.. before.Limits, .. after.Limits], cancellationToken))
            .ToDictionary(used => used.Kind, StringComparer.OrdinalIgnoreCase);
        var notes = new List<SubscriptionPlanChangeNote>();

        foreach (var kind in before.Limits.Keys.Union(after.Limits.Keys, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
        {
            var used = usage.GetValueOrDefault(kind);

            if (Compare(used?.Name ?? kind, GetLimit(before, kind), GetLimit(after, kind), used) is { } note)
            {
                notes.Add(note);
            }
        }

        if (!string.Equals(before.FeatureProfile ?? string.Empty, after.FeatureProfile ?? string.Empty, StringComparison.OrdinalIgnoreCase))
        {
            notes.Add(new SubscriptionPlanChangeNote(SubscriptionPlanChangeNoteKind.Loss, S["Your site can turn on other features than now. What is turned on and not in the new plan keeps working and can't be turned on again."]));
        }

        return notes;
    }

    private SubscriptionPlanChangeNote Compare(string name, long? before, long? after, ChildTenantUsage used)
    {
        if (before == after)
        {
            return null;
        }

        if (after is { } limit && used?.Amount > limit)
        {
            return new SubscriptionPlanChangeNote(
                SubscriptionPlanChangeNoteKind.StopsGrowing,
                S["{0}: you use {1}, and the new plan includes {2}. You keep what you have, and can't add more.", name, used.Used, Write(after, used)]);
        }

        return new SubscriptionPlanChangeNote(
            after is null || (before is not null && after > before) ? SubscriptionPlanChangeNoteKind.Gain : SubscriptionPlanChangeNoteKind.Loss,
            S["{0}: {1}. Now: {2}.", name, Write(after, used), Write(before, used)]);
    }

    private string Write(long? limit, ChildTenantUsage used)
        => limit is not { } amount
            ? S["no limit"]
            : used?.Texts.GetValueOrDefault(amount) ?? amount.ToString("N0", CultureInfo.CurrentCulture);

    private async Task<ChildTenantInfo> FindChildAsync(SubscriptionEntitlement entitlement, CancellationToken cancellationToken)
        => entitlement.Data?.GetValueOrDefault(SubscriptionConstants.EntitlementData.ProvisioningJobId) is { Length: > 0 } jobId &&
            await _jobs.FindByIdAsync(jobId, cancellationToken) is { } job
                ? await _children.FindAsync(job, cancellationToken)
                : null;

    private static SubscriptionEntitlement FindSite(Subscription subscription)
        => subscription.Entitlements.FirstOrDefault(entitlement => string.Equals(entitlement.Kind, SubscriptionConstants.EntitlementKinds.Tenant, StringComparison.OrdinalIgnoreCase));

    private static long? GetLimit(ChildTenantPlan plan, string kind)
        => plan.Limits.TryGetValue(kind, out var limit) ? limit : null;

    private static string GetRecipe(ContentItem plan)
        => plan is not null && plan.TryGet<TenantOnboardingPart>(out var part) && !string.IsNullOrWhiteSpace(part.RecipeName) ? part.RecipeName.Trim() : null;
}
