using System.ComponentModel.DataAnnotations;
using CrestApps.Core;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.ServiceLevels.Core.Services;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.ServiceLevels.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ServiceLevels.Core.Handlers;

/// <summary>
/// Tidies and validates service level policies, and stamps when they were created and changed.
/// </summary>
internal sealed class ServiceLevelPolicyHandler : CatalogEntryHandlerBase<ServiceLevelPolicy>
{
    private const int NameLength = 255;

    private readonly ServiceLevelPolicyStore _store;
    private readonly IClock _clock;
    private readonly IOpenHoursService _openHours;
    private readonly IEnumerable<IServiceLevelScopeProvider> _scopes;

    internal readonly IStringLocalizer S;

    public ServiceLevelPolicyHandler(
        ServiceLevelPolicyStore store,
        IClock clock,
        IOpenHoursService openHours,
        IEnumerable<IServiceLevelScopeProvider> scopes,
        IStringLocalizer<ServiceLevelPolicyHandler> stringLocalizer)
    {
        _store = store;
        _clock = clock;
        _openHours = openHours;
        _scopes = scopes;
        S = stringLocalizer;
    }

    public override Task InitializingAsync(InitializingContext<ServiceLevelPolicy> context, CancellationToken cancellationToken = default)
    {
        // A recipe creates the entry from its JSON.
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task InitializedAsync(InitializedContext<ServiceLevelPolicy> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    public override async Task CreatingAsync(CreatingContext<ServiceLevelPolicy> context, CancellationToken cancellationToken = default)
    {
        Tidy(context.Model);
        await KeyPrioritiesAsync(context.Model, cancellationToken);

        if (context.Model.CreatedUtc == default)
        {
            context.Model.CreatedUtc = _clock.UtcNow;
        }
    }

    public override async Task UpdatingAsync(UpdatingContext<ServiceLevelPolicy> context, CancellationToken cancellationToken = default)
    {
        // A recipe updates the entry from its JSON; the editor has already changed it.
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        Tidy(context.Model);
        await KeyPrioritiesAsync(context.Model, cancellationToken);
        context.Model.ModifiedUtc = _clock.UtcNow;
    }

    // Targets follow the priority's key, not its name, so renaming a priority keeps its targets.
    private Task<bool> KeyPrioritiesAsync(ServiceLevelPolicy policy, CancellationToken cancellationToken)
        => ServiceLevelPriorityKeys.KeyByIdAsync(policy, _scopes.FirstOrDefault(scope => string.Equals(scope.Name, policy.Scope, StringComparison.OrdinalIgnoreCase)), cancellationToken);

    public override async Task ValidatingAsync(ValidatingContext<ServiceLevelPolicy> context, CancellationToken cancellationToken = default)
    {
        var policy = context.Model;

        if (policy.Targets?.Any(target => target is not null && target.Minutes < 0) == true)
        {
            context.Result.Fail(new ValidationResult(S["A target is a number of minutes greater than zero."], [nameof(ServiceLevelPolicy.Targets)]));
        }

        Tidy(policy);

        if (string.IsNullOrEmpty(policy.Name))
        {
            context.Result.Fail(new ValidationResult(S["The name is required."], [nameof(ServiceLevelPolicy.Name)]));
        }

        else if (policy.Name.Length > NameLength)
        {
            context.Result.Fail(new ValidationResult(S["The name can be at most {0} characters long.", NameLength], [nameof(ServiceLevelPolicy.Name)]));
        }

        if (!string.IsNullOrEmpty(policy.ItemId) && !UniqueId.IsValid(policy.ItemId))
        {
            context.Result.Fail(new ValidationResult(S["The policy ID is not a valid ID."], [nameof(ServiceLevelPolicy.ItemId)]));
        }

        if (string.IsNullOrEmpty(policy.Scope))
        {
            context.Result.Fail(new ValidationResult(S["Choose what the policy is for."], [nameof(ServiceLevelPolicy.Scope)]));
        }
        else if (!_scopes.Any(scope => string.Equals(scope.Name, policy.Scope, StringComparison.OrdinalIgnoreCase)))
        {
            context.Result.Fail(new ValidationResult(S["The policy is for something this site doesn't have: {0}.", policy.Scope], [nameof(ServiceLevelPolicy.Scope)]));
        }

        // A schedule that no longer exists, or that never opens, would make every timer count around the clock.
        if (!string.IsNullOrEmpty(policy.HoursScheduleId))
        {
            var now = _clock.UtcNow;
            var windows = await _openHours.GetOpenWindowsAsync(policy.HoursScheduleId, now, now.AddDays(366), cancellationToken: cancellationToken);

            if (windows is null)
            {
                context.Result.Fail(new ValidationResult(S["The business hours schedule no longer exists."], [nameof(ServiceLevelPolicy.HoursScheduleId)]));
            }
            else if (windows.Count == 0)
            {
                context.Result.Fail(new ValidationResult(S["The business hours schedule is never open, so no target could be met."], [nameof(ServiceLevelPolicy.HoursScheduleId)]));
            }
        }

        if (policy.WarningPercent is < 1 or > 99)
        {
            context.Result.Fail(new ValidationResult(S["The warning point is a percentage from 1 to 99."], [nameof(ServiceLevelPolicy.WarningPercent)]));
        }

        if (policy.AttainmentGoalPercent is < 1 or > 100)
        {
            context.Result.Fail(new ValidationResult(S["The attainment goal is a percentage from 1 to 100."], [nameof(ServiceLevelPolicy.AttainmentGoalPercent)]));
        }

        if (!string.IsNullOrEmpty(policy.Name) && !string.IsNullOrEmpty(policy.Scope)
            && await _store.FindByNameAsync(policy.Scope, policy.Name, cancellationToken) is { } existing
            && !string.Equals(existing.ItemId, policy.ItemId, StringComparison.Ordinal))
        {
            context.Result.Fail(new ValidationResult(S["Another policy has this name."], [nameof(ServiceLevelPolicy.Name)]));
        }
    }

    // One target per metric and priority, without the empty ones the editor posts.
    private static void Tidy(ServiceLevelPolicy policy)
    {
        policy.Name = policy.Name?.Trim();
        policy.Description = string.IsNullOrWhiteSpace(policy.Description) ? null : policy.Description.Trim();
        policy.Scope = policy.Scope?.Trim();
        policy.HoursScheduleId = string.IsNullOrWhiteSpace(policy.HoursScheduleId) ? null : policy.HoursScheduleId.Trim();

        policy.Targets = [.. (policy.Targets ?? [])
            .Where(target => target is not null && target.Minutes > 0 && !string.IsNullOrWhiteSpace(target.Metric))
            .Select(target => new ServiceLevelTarget
            {
                Metric = target.Metric.Trim(),
                Priority = string.IsNullOrWhiteSpace(target.Priority) ? null : target.Priority.Trim(),
                Minutes = target.Minutes,
            })
            .GroupBy(target => (target.Metric.ToUpperInvariant(), target.Priority?.ToUpperInvariant()))
            .Select(group => group.Last())];
    }
}
