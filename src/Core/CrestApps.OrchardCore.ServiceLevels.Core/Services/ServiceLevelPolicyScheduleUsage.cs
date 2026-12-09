using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.ServiceLevels.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ServiceLevels.Core.Services;

/// <summary>
/// Keeps a business hours schedule from being deleted while a service level policy counts its targets on it. Running
/// timers keep the schedule of their policy (they are retargeted when the policy changes), so the policy is what uses
/// the schedule: deleting the schedule would make every timer of the policy count around the clock.
/// </summary>
public sealed class ServiceLevelPolicyScheduleUsage : IBusinessHoursScheduleUsageProvider
{
    private readonly IServiceLevelPolicyManager _policies;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ServiceLevelPolicyScheduleUsage"/> class.
    /// </summary>
    /// <param name="policies">The policy manager.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ServiceLevelPolicyScheduleUsage(IServiceLevelPolicyManager policies, IStringLocalizer<ServiceLevelPolicyScheduleUsage> stringLocalizer)
    {
        _policies = policies;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetUsagesAsync(string scheduleId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(scheduleId))
        {
            return [];
        }

        return [.. (await _policies.GetAllAsync(cancellationToken))
            .Where(policy => string.Equals(policy.HoursScheduleId, scheduleId, StringComparison.Ordinal))
            .OrderBy(policy => policy.Name, StringComparer.OrdinalIgnoreCase)
            .Select(policy => S["Service level policy: {0}", policy.Name].Value)];
    }
}
