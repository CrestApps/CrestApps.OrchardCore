using CrestApps.Core.Services;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// Keeps a business hours schedule from being deleted while a ticket desk counts its service levels and elapsed-time
/// events on it: the desk would count around the clock without a word.
/// </summary>
internal sealed class TicketDeskScheduleUsage : IBusinessHoursScheduleUsageProvider
{
    private readonly ICatalog<TicketDesk> _desks;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketDeskScheduleUsage"/> class.
    /// </summary>
    /// <param name="desks">The desks.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TicketDeskScheduleUsage(ICatalog<TicketDesk> desks, IStringLocalizer<TicketDeskScheduleUsage> stringLocalizer)
    {
        _desks = desks;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetUsagesAsync(string scheduleId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(scheduleId))
        {
            return [];
        }

        return [.. (await _desks.GetAllAsync(cancellationToken))
            .Where(desk => string.Equals(desk.HoursScheduleId, scheduleId, StringComparison.Ordinal))
            .OrderBy(desk => desk.Name, StringComparer.OrdinalIgnoreCase)
            .Select(desk => S["Ticket desk: {0}", desk.Name].Value)];
    }
}
