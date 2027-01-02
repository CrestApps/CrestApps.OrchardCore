using CrestApps.OrchardCore.Workforce.Core;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Workforce.AI;

/// <summary>
/// Reads the arguments the tools that ask for time off share: the type, the days, and the part of a day. Text that can't
/// be read is refused, because leaving it out would ask for other days than the person meant.
/// </summary>
internal static class TimeOffRequestArguments
{
    /// <summary>
    /// Reads the request.
    /// </summary>
    /// <param name="arguments">The arguments of the tool invocation.</param>
    /// <param name="workerId">The worker who would be off.</param>
    /// <param name="types">The types the caller may ask for.</param>
    /// <returns>The request and its type, or why it can't be read.</returns>
    public static (TimeOffRequestInput Input, TimeOffType Type, string Error) Read(AIFunctionArguments arguments, string workerId, IReadOnlyCollection<TimeOffType> types)
    {
        var typeName = WorkforceAdminTools.Read(arguments, "typeName");
        var type = types.FirstOrDefault(item => WorkforceNames.Normalize(item.Name) == WorkforceNames.Normalize(typeName));

        if (type is null)
        {
            var known = string.Join(", ", types.Select(item => item.Name));

            return (null, null, typeName is null
                ? $"Say which type of time off (typeName). The types are: {known}."
                : $"There is no time-off type called '{typeName}'. The types are: {known}.");
        }

        if (WorkforceAdminTools.ReadDate(arguments, "startDate") is not { } start)
        {
            return (null, null, "Give the first day as yyyy-MM-dd (startDate).");
        }

        var end = WorkforceAdminTools.ReadDate(arguments, "endDate");

        if (end is null && WorkforceAdminTools.Read(arguments, "endDate") is not null)
        {
            return (null, null, "Give the last day as yyyy-MM-dd (endDate), or leave it out for one day.");
        }

        var startTime = WorkforceAdminTools.ReadTime(arguments, "startTime");
        var endTime = WorkforceAdminTools.ReadTime(arguments, "endTime");
        var hasStartTime = WorkforceAdminTools.Read(arguments, "startTime") is not null;
        var hasEndTime = WorkforceAdminTools.Read(arguments, "endTime") is not null;

        if ((hasStartTime || hasEndTime) && (startTime is null || endTime is null))
        {
            return (null, null, "For part of a day, give both startTime and endTime as HH:mm, such as 13:00 and 17:00. Leave both out for whole days.");
        }

        if (hasStartTime && end is not null && end != start)
        {
            return (null, null, "Part of a day is one day: leave endDate out, or leave startTime and endTime out for whole days.");
        }

        var input = new TimeOffRequestInput
        {
            WorkerId = workerId,
            TypeId = type.ItemId,
            StartDate = start,
            EndDate = end ?? start,
            StartTime = startTime,
            EndTime = endTime,
            Reason = WorkforceAdminTools.Read(arguments, "reason"),
        };

        return (input, type, null);
    }
}
