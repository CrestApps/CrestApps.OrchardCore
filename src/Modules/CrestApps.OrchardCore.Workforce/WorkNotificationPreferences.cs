using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using CrestApps.OrchardCore.Workforce.Portal;

namespace CrestApps.OrchardCore.Workforce;

internal static class WorkNotificationPreferences
{
    internal static readonly WorkforceNotificationKind[] Offered =
    [
        WorkforceNotificationKind.SchedulePublished,
        WorkforceNotificationKind.ShiftChanged,
        WorkforceNotificationKind.TimeOff,
        WorkforceNotificationKind.OpenShift,
        WorkforceNotificationKind.ShiftTrade,
        WorkforceNotificationKind.ShiftReminder,
        WorkforceNotificationKind.Timesheet,
        WorkforceNotificationKind.Attendance,
    ];

    internal static bool ValidReminder(int minutes) => minutes is 0 or 15 or 30 or 60 or 120 or 240;

    internal static void Apply(WorkerPortalSettings settings, IEnumerable<IWorkforceNotificationChannel> channels,
        HashSet<string> enabledChannels, HashSet<string> enabledKinds, int minutes, TimeOnly? start, TimeOnly? end)
    {
        settings.DisabledChannels = channels.Where(c => c.CanBeTurnedOff && !enabledChannels.Contains(c.Name)).Select(c => c.Name).ToList();
        settings.DisabledKinds = [.. settings.DisabledKinds.Where(k => !Offered.Contains(k)), .. Offered.Where(k => !enabledKinds.Contains(k.ToString()))];
        settings.ReminderMinutes = ValidReminder(minutes) ? minutes : settings.ReminderMinutes;
        settings.QuietStart = end.HasValue ? start : null;
        settings.QuietEnd = start.HasValue ? end : null;
    }
}
