using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;

/// <summary>
/// Approved Workforce time off: whole days, or the hours of a partial day.
/// </summary>
public sealed class WorkforceTimeOffCapacitySource : ICapacityInputSource
{
    private const int MaxRequests = 5000;

    private readonly ITimeOffRequestService _requests;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkforceTimeOffCapacitySource"/> class.
    /// </summary>
    /// <param name="requests">The time-off requests.</param>
    public WorkforceTimeOffCapacitySource(ITimeOffRequestService requests)
    {
        _requests = requests;
    }

    /// <inheritdoc/>
    public int Order => 100;

    /// <inheritdoc/>
    public async Task ContributeAsync(CapacityInputContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var people = context.People.ToDictionary(person => person.StaffMemberId, StringComparer.Ordinal);

        if (people.Count == 0)
        {
            return;
        }

        var (_, requests) = await _requests.PageAsync(new TimeOffRequestQuery
        {
            Status = TimeOffRequestStatus.Approved,
            From = context.From.AddDays(-1),
            To = context.To.AddDays(1),
        }, 0, MaxRequests, cancellationToken);

        foreach (var request in requests)
        {
            if (string.IsNullOrEmpty(request.WorkerId) || !people.TryGetValue(request.WorkerId, out var person))
            {
                continue;
            }

            if (request.IsPartialDay)
            {
                var zone = string.IsNullOrEmpty(request.TimeZoneId) ? person.Input.TimeZoneId : request.TimeZoneId;

                for (var date = request.StartDate; date <= request.EndDate; date = date.AddDays(1))
                {
                    person.Input.Absences.Add(new CapacityAbsence
                    {
                        StartUtc = CalendarTime.ToUtc(date.ToDateTime(request.StartTime.Value), zone),
                        EndUtc = CalendarTime.ToUtc(date.ToDateTime(request.EndTime.Value), zone),
                    });
                }
            }
            else
            {
                person.Input.TimeOff.Add(new CapacityDateRange(request.StartDate, request.EndDate));
            }
        }
    }
}
