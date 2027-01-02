using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.OutboundRules.Core.Facts;

/// <summary>
/// Gives the business hours schedules the contact has to keep besides the law's hours.
/// </summary>
public sealed class OwnHoursFactSource : IOutboundFactSource
{
    private readonly IEnumerable<IHoursScheduleSource> _schedules;
    private readonly OutboundRulesSettingsReader _settings;

    /// <summary>
    /// Initializes a new instance of the <see cref="OwnHoursFactSource"/> class.
    /// </summary>
    /// <param name="schedules">The sources of schedules.</param>
    /// <param name="settings">The settings reader.</param>
    public OwnHoursFactSource(
        IEnumerable<IHoursScheduleSource> schedules,
        OutboundRulesSettingsReader settings)
    {
        _schedules = schedules;
        _settings = settings;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Keys { get; } =
    [
        OutboundFactKeys.OwnHours,
    ];

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var settings = await _settings.GetAsync();
        var schedules = new List<OwnHoursSchedule>();

        await AddAsync(settings.CallingScheduleId, settings.CallingScheduleAtPersonsPlace);

        if (!string.Equals(context.Request.HoursScheduleId, settings.CallingScheduleId, StringComparison.Ordinal))
        {
            await AddAsync(context.Request.HoursScheduleId, context.Request.HoursScheduleAtPersonsPlace);
        }

        return
        [
            OutboundFact.Known(OutboundFactKeys.OwnHours, new OwnHoursFact
            {
                Schedules = [.. schedules],
            }),
        ];

        async Task AddAsync(string scheduleId, bool atPersonsPlace)
        {
            if (string.IsNullOrEmpty(scheduleId))
            {
                return;
            }

            foreach (var source in _schedules)
            {
                var schedule = await source.FindAsync(scheduleId, cancellationToken);

                if (schedule is null)
                {
                    continue;
                }

                var name = (await source.ListAsync(cancellationToken)).FirstOrDefault(option => option.Id == scheduleId)?.Name;

                schedules.Add(new OwnHoursSchedule
                {
                    Name = name ?? scheduleId,
                    Schedule = schedule,
                    AtPersonsPlace = atPersonsPlace,
                });

                return;
            }

            // A schedule somebody deleted said when people may be contacted. Without it that isn't known any more.
            throw new InvalidOperationException($"The business hours schedule '{scheduleId}' doesn't exist.");
        }
    }
}
