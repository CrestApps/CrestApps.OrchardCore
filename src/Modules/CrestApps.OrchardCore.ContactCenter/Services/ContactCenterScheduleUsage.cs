using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.ContactCenter.Services;

/// <summary>
/// The contact center records that follow a business hours schedule: queues and entry points, dialer profiles that use
/// it as a calling calendar (also per region), and manual dialing compliance's calling calendar. Each is read only
/// while its feature is on, so a schedule one of them counts on is not deleted.
/// </summary>
internal sealed class ContactCenterScheduleUsage : IBusinessHoursScheduleUsageProvider
{
    private readonly IActivityQueueManager _queueManager;
    private readonly IContactCenterEntryPointManager _entryPointManager;
    private readonly IDialerProfileManager _dialerProfileManager;
    private readonly IOptions<ManualDialingComplianceOptions> _complianceOptions;

    // Managers for disabled features are absent from the tenant's service collection.
    public ContactCenterScheduleUsage(
        IEnumerable<IActivityQueueManager> queueManagers,
        IEnumerable<IContactCenterEntryPointManager> entryPointManagers,
        IEnumerable<IDialerProfileManager> dialerProfileManagers,
        IEnumerable<IOptions<ManualDialingComplianceOptions>> complianceOptionss)
    {
        _queueManager = queueManagers.LastOrDefault();
        _entryPointManager = entryPointManagers.LastOrDefault();
        _dialerProfileManager = dialerProfileManagers.LastOrDefault();
        _complianceOptions = complianceOptionss.LastOrDefault();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetUsagesAsync(string scheduleId, CancellationToken cancellationToken = default)
    {
        var uses = new List<string>();

        if (string.IsNullOrEmpty(scheduleId))
        {
            return uses;
        }

        if (_queueManager is { } queues)
        {
            foreach (var queue in await queues.GetAllAsync(cancellationToken))
            {
                if (string.Equals(queue?.BusinessHoursCalendarId, scheduleId, StringComparison.OrdinalIgnoreCase))
                {
                    uses.Add($"Queue '{queue.Name}' follows it.");
                }
            }
        }

        if (_entryPointManager is { } entryPoints)
        {
            foreach (var entryPoint in await entryPoints.GetAllAsync(cancellationToken))
            {
                if (string.Equals(entryPoint?.BusinessHoursCalendarId, scheduleId, StringComparison.OrdinalIgnoreCase))
                {
                    uses.Add($"Entry point '{entryPoint.Name}' follows it.");
                }
            }
        }

        if (_dialerProfileManager is { } dialerProfiles)
        {
            foreach (var profile in await dialerProfiles.GetAllAsync(cancellationToken))
            {
                if (profile is not null &&
                    (string.Equals(profile.CallingCalendarId, scheduleId, StringComparison.OrdinalIgnoreCase) ||
                    (profile.RegionalCallingCalendarIds?.Values ?? []).Any(value => string.Equals(value, scheduleId, StringComparison.OrdinalIgnoreCase))))
                {
                    uses.Add($"Dialer profile '{profile.Name}' uses it as a calling calendar.");
                }
            }
        }

        // Manual dialing compliance is configured in the tenant's configuration, not on a page, so it is named as such.
        var compliance = _complianceOptions?.Value;

        if (compliance is not null && string.Equals(compliance.CallingCalendarId, scheduleId, StringComparison.OrdinalIgnoreCase))
        {
            uses.Add("Manual dialing compliance (in the site's configuration) uses it as the calling calendar.");
        }

        return uses;
    }
}
