using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Scheduling.Models;

namespace CrestApps.OrchardCore.Learning.Classes.AITools;

/// <summary>
/// The base of the class AI tools: it describes a session the same way for staff and learners, its times in the user's
/// time zone.
/// </summary>
internal abstract class ClassToolBase : LearningToolBase
{
    /// <summary>
    /// Describes the meetings of a session, each with its local start and end.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="session">The session.</param>
    /// <returns>The meetings.</returns>
    protected static async Task<IReadOnlyList<object>> MeetingsAsync(IServiceProvider services, SchedulingSession session)
    {
        var meetings = new List<object>();

        foreach (var meeting in session.Meetings.OrderBy(meeting => meeting.StartUtc))
        {
            meetings.Add(new
            {
                start = await LocalAsync(services, meeting.StartUtc),
                end = await LocalAsync(services, meeting.EndUtc),
            });
        }

        return meetings;
    }
}
