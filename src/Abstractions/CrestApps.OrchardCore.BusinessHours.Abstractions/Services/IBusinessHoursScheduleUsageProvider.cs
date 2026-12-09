namespace CrestApps.OrchardCore.BusinessHours.Services;

/// <summary>
/// Says which of a module's records use a business hours schedule, such as the ticket desks, queues or service level
/// policies that name it, so the schedule isn't deleted while they do: a record whose schedule is gone counts around
/// the clock without a word. Register one with
/// <see cref="BusinessHoursServiceCollectionExtensions.AddBusinessHoursScheduleUsage{TProvider}"/>, and read them all
/// with <see cref="BusinessHoursScheduleUsages.GetUsagesAsync"/>.
/// </summary>
public interface IBusinessHoursScheduleUsageProvider
{
    /// <summary>
    /// Lists the records that use a schedule.
    /// </summary>
    /// <param name="scheduleId">The schedule's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A name for each record that uses it, such as "Ticket desk: Support"; empty when none does.</returns>
    Task<IReadOnlyList<string>> GetUsagesAsync(string scheduleId, CancellationToken cancellationToken = default);
}
