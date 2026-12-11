using System.Security.Claims;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Learning.Classes.Models;
using CrestApps.OrchardCore.Learning.Classes.ViewModels;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Classes.Services;

/// <summary>
/// What the admin pages of a class item's sessions do, for those pages and the class AI tools alike: load a class or a
/// session the person may manage (<see cref="ClassesAdminScope"/>), list the sessions with their places, fill and save
/// the session editor with its checks, cancel a session, read the roster and record attendance.
/// </summary>
public sealed class ClassSessionAdmin
{
    /// <summary>
    /// The appointment states a roster shows.
    /// </summary>
    public static readonly AppointmentStatus[] OnRoster = [AppointmentStatus.Held, AppointmentStatus.Requested, AppointmentStatus.Confirmed, AppointmentStatus.Completed, AppointmentStatus.NoShow];

    /// <summary>
    /// The appointment states whose attendance can be marked.
    /// </summary>
    public static readonly AppointmentStatus[] Markable = [AppointmentStatus.Requested, AppointmentStatus.Confirmed, AppointmentStatus.Completed, AppointmentStatus.NoShow];

    private readonly IContentManager _contentManager;
    private readonly ClassesAdminScope _scope;
    private readonly ISchedulingSessionService _sessions;
    private readonly LearnerUserLookup _users;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ClassSessionAdmin"/> class.
    /// </summary>
    public ClassSessionAdmin(
        IContentManager contentManager,
        ClassesAdminScope scope,
        ISchedulingSessionService sessions,
        LearnerUserLookup users,
        ILocalClock localClock,
        IStringLocalizer<ClassSessionAdmin> stringLocalizer)
    {
        _contentManager = contentManager;
        _scope = scope;
        _sessions = sessions;
        _users = users;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Loads a class item (its latest version) when the person may manage its sessions.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="classItemId">The class item.</param>
    /// <returns>The class item, or why it is not given.</returns>
    public async Task<ClassAdminLoad> LoadClassAsync(ClaimsPrincipal user, string classItemId)
    {
        var classItem = string.IsNullOrEmpty(classItemId) ? null : await _contentManager.GetAsync(classItemId, VersionOptions.Latest);

        if (classItem is null || !classItem.Has<ClassPart>())
        {
            return new ClassAdminLoad(null, null, Found: false, Allowed: false);
        }

        return new ClassAdminLoad(classItem, null, Found: true, Allowed: await _scope.CanManageAsync(user, classItem));
    }

    /// <summary>
    /// Loads a session of a class with its class item when the person may manage it. Sessions of anything else than a
    /// class are not found.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="sessionId">The session.</param>
    /// <returns>The session and class item, or why they are not given.</returns>
    public async Task<ClassAdminLoad> LoadSessionAsync(ClaimsPrincipal user, string sessionId)
    {
        var session = string.IsNullOrEmpty(sessionId) ? null : await _sessions.FindByIdAsync(sessionId);

        if (session is null || session.Source != ClassesConstants.SessionSource)
        {
            return new ClassAdminLoad(null, null, Found: false, Allowed: false);
        }

        var load = await LoadClassAsync(user, session.SourceId);

        return load with { Session = session };
    }

    /// <summary>
    /// Lists the sessions of a class item, soonest first, with the places taken and the people waiting.
    /// </summary>
    /// <param name="classItemId">The class item.</param>
    /// <returns>The rows.</returns>
    public async Task<IReadOnlyList<ClassSessionRow>> ListSessionsAsync(string classItemId)
    {
        var rows = new List<ClassSessionRow>();

        foreach (var session in (await _sessions.ListBySourceAsync(ClassesConstants.SessionSource, classItemId)).OrderBy(session => session.StartUtc))
        {
            rows.Add(new ClassSessionRow
            {
                Session = session,
                Taken = session.Status == SchedulingSessionStatus.Scheduled ? await _sessions.CountTakenAsync(session.ItemId) : 0,
                Waiting = session.Status == SchedulingSessionStatus.Scheduled
                    ? (await _sessions.ListWaitlistAsync(session.ItemId)).Count(entry => entry.Status == WaitlistStatus.Waiting)
                    : 0,
            });
        }

        return rows;
    }

    /// <summary>
    /// Makes a new session of a class item, with the class's appointment type and resources.
    /// </summary>
    /// <param name="classItem">The class item.</param>
    /// <returns>The session, not saved.</returns>
    public static SchedulingSession NewSession(ContentItem classItem)
    {
        ArgumentNullException.ThrowIfNull(classItem);

        var part = classItem.Get<ClassPart>(nameof(ClassPart));

        return new SchedulingSession
        {
            Source = ClassesConstants.SessionSource,
            SourceId = classItem.ContentItemId,
            AppointmentTypeId = part.AppointmentTypeId,
            ResourceIds = [.. part.ResourceIds ?? []],
        };
    }

    /// <summary>
    /// Fills the editor of a new session with the class's defaults.
    /// </summary>
    /// <param name="classItem">The class item.</param>
    /// <returns>The editor model.</returns>
    public static ClassSessionEditViewModel NewEditor(ContentItem classItem)
    {
        ArgumentNullException.ThrowIfNull(classItem);

        var part = classItem.Get<ClassPart>(nameof(ClassPart));

        return new ClassSessionEditViewModel
        {
            Title = classItem.DisplayText,
            Meetings = [new ClassMeetingRow()],
            Capacity = part.Capacity,
            Location = part.Location,
            MeetingUrl = part.MeetingUrl,
            WaitlistMode = part.WaitlistMode,
        };
    }

    /// <summary>
    /// Fills the editor of a session from what it holds, its times in the user's time zone.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <returns>The editor model.</returns>
    public async Task<ClassSessionEditViewModel> EditorForAsync(SchedulingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var model = new ClassSessionEditViewModel
        {
            Title = session.Title,
            Meetings = await ClassSessionMeetings.ToRowsAsync(_localClock, session.Meetings),
            Capacity = session.Capacity,
            Location = session.Location,
            MeetingUrl = session.MeetingUrl,
            RegistrationOpens = await ToLocalAsync(session.RegistrationOpensUtc),
            RegistrationCloses = await ToLocalAsync(session.RegistrationClosesUtc),
            WaitlistMode = session.WaitlistMode,
            OfferHours = session.OfferHours,
        };

        if (model.Meetings.Count == 0)
        {
            model.Meetings.Add(new ClassMeetingRow());
        }

        return model;
    }

    /// <summary>
    /// Checks the editor's values as the session editor does.
    /// </summary>
    /// <param name="model">The values, times in the user's time zone.</param>
    /// <returns>The problems, by field.</returns>
    public async Task<IReadOnlyList<ClassSessionProblem>> ValidateAsync(ClassSessionEditViewModel model)
        => (await CheckAsync(model)).Problems;

    /// <summary>
    /// Checks the editor's values as the session editor does and, when they are right, saves the session through
    /// <see cref="ISchedulingSessionService"/>, which tells the learners of a booked session that moves.
    /// </summary>
    /// <param name="classItem">The class item.</param>
    /// <param name="session">The session (new or stored).</param>
    /// <param name="model">The values, times in the user's time zone.</param>
    /// <param name="actor">Who saves.</param>
    /// <returns>The problems, by field; none when the session is saved.</returns>
    public async Task<IReadOnlyList<ClassSessionProblem>> SaveAsync(ContentItem classItem, SchedulingSession session, ClassSessionEditViewModel model, string actor)
    {
        ArgumentNullException.ThrowIfNull(classItem);
        ArgumentNullException.ThrowIfNull(session);

        var check = await CheckAsync(model);

        if (check.Problems.Count > 0)
        {
            return check.Problems;
        }

        // A session made before the class had an appointment type takes the class's type now.
        if (string.IsNullOrEmpty(session.AppointmentTypeId))
        {
            session.AppointmentTypeId = classItem.Get<ClassPart>(nameof(ClassPart)).AppointmentTypeId;
        }

        session.Title = string.IsNullOrWhiteSpace(model.Title) ? classItem.DisplayText : model.Title.Trim();
        session.Meetings = [.. check.Meetings];
        session.Capacity = model.Capacity;
        session.Location = string.IsNullOrWhiteSpace(model.Location) ? null : model.Location.Trim();
        session.MeetingUrl = check.MeetingUrl;
        session.RegistrationOpensUtc = check.OpensUtc;
        session.RegistrationClosesUtc = check.ClosesUtc;
        session.WaitlistMode = model.WaitlistMode;
        session.OfferHours = Math.Max(model.OfferHours, 1);

        return (await _sessions.SaveAsync(session, actor))
            .Select(error => new ClassSessionProblem(string.Empty, new LocalizedString(error, error)))
            .ToArray();
    }

    /// <summary>
    /// Counts the places taken in a session.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <returns>The places taken.</returns>
    public Task<int> CountTakenAsync(SchedulingSession session)
        => _sessions.CountTakenAsync(session.ItemId);

    /// <summary>
    /// Cancels a session with the reason its learners are told; its registrations and waitlist are cancelled.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="reason">Why; required.</param>
    /// <param name="actor">Who cancels.</param>
    /// <returns>What happened.</returns>
    public async Task<ClassSessionCancelOutcome> CancelAsync(SchedulingSession session, string reason, string actor)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (string.IsNullOrWhiteSpace(reason))
        {
            return ClassSessionCancelOutcome.ReasonRequired;
        }

        var cancelled = await _sessions.CancelAsync(session.ItemId, reason.Trim(), actor);

        return cancelled is { Status: SchedulingSessionStatus.Cancelled } ? ClassSessionCancelOutcome.Cancelled : ClassSessionCancelOutcome.Busy;
    }

    /// <summary>
    /// Reads a session's roster (the registrations on it, by name) and its waitlist in order.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <returns>The roster.</returns>
    public async Task<ClassRoster> GetRosterAsync(SchedulingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var registrations = (await _sessions.ListRegistrationsAsync(session.ItemId))
            .Where(appointment => OnRoster.Contains(appointment.Status))
            .ToList();
        var waiting = (await _sessions.ListWaitlistAsync(session.ItemId))
            .Where(entry => entry.Status is WaitlistStatus.Waiting or WaitlistStatus.Notified)
            .ToList();
        var names = await _users.GetUserNamesAsync(registrations.Select(appointment => appointment.UserId).Concat(waiting.Select(entry => entry.UserId)));
        var rows = registrations
            .Select(appointment => new ClassRosterRow
            {
                Appointment = appointment,
                Name = Name(names, appointment.UserId, appointment.CustomerName),
                CanMark = session.Status == SchedulingSessionStatus.Scheduled && Markable.Contains(appointment.Status),
                TotalMinutes = session.TotalMinutes,
            })
            .OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return new ClassRoster(
            rows,
            [.. waiting.Select((entry, index) => new ClassWaitlistRow
            {
                Entry = entry,
                Name = Name(names, entry.UserId, entry.CustomerName),
                Position = index + 1,
            })]);
    }

    /// <summary>
    /// Records attendance on a session's markable registrations. Only the registrations of this session are marked; any
    /// other id is ignored. A partial attendance needs the minutes attended and is not saved without them.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="attendance">The attendance by appointment id.</param>
    /// <param name="minutes">The minutes attended by appointment id, for partial attendance.</param>
    /// <param name="actor">Who marks.</param>
    /// <returns>How many registrations changed, and how many partial attendances were not saved for want of minutes.</returns>
    public async Task<ClassAttendanceOutcome> RecordAttendanceAsync(SchedulingSession session, IDictionary<string, AppointmentAttendance> attendance, IDictionary<string, int?> minutes, string actor)
    {
        ArgumentNullException.ThrowIfNull(session);

        var marks = new List<SessionAttendanceMark>();
        var missingMinutes = 0;

        foreach (var appointment in (await _sessions.ListRegistrationsAsync(session.ItemId)).Where(appointment => Markable.Contains(appointment.Status)))
        {
            if (attendance is null || !attendance.TryGetValue(appointment.ItemId, out var mark))
            {
                continue;
            }

            int? markedMinutes = null;

            if (mark == AppointmentAttendance.Partial)
            {
                if (minutes is null || !minutes.TryGetValue(appointment.ItemId, out markedMinutes) || markedMinutes is not > 0)
                {
                    missingMinutes++;

                    continue;
                }
            }

            marks.Add(new SessionAttendanceMark(appointment.ItemId, mark, markedMinutes));
        }

        var changed = await _sessions.RecordAttendanceAsync(session.ItemId, marks, actor);

        return new ClassAttendanceOutcome(changed, missingMinutes);
    }

    private async Task<ClassSessionCheck> CheckAsync(ClassSessionEditViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        var problems = new List<ClassSessionProblem>();
        var conversion = await ClassSessionMeetings.ToUtcAsync(_localClock, model.Meetings);

        foreach (var row in conversion.InvalidRows)
        {
            problems.Add(new ClassSessionProblem($"{nameof(model.Meetings)}[{row}].{nameof(ClassMeetingRow.End)}", S["Give meeting {0} a start and an end after it.", row + 1]));
        }

        if (conversion.Meetings.Count == 0)
        {
            problems.Add(new ClassSessionProblem(nameof(model.Meetings), S["Add at least one meeting with a date, a start and an end."]));
        }

        if (model.Capacity < 1)
        {
            problems.Add(new ClassSessionProblem(nameof(model.Capacity), S["The capacity must be at least one."]));
        }

        var meetingUrl = string.IsNullOrWhiteSpace(model.MeetingUrl) ? null : model.MeetingUrl.Trim();

        if (meetingUrl is not null &&
            (!Uri.TryCreate(meetingUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)))
        {
            problems.Add(new ClassSessionProblem(nameof(model.MeetingUrl), S["Paste a full meeting link that starts with https://."]));
        }

        var opensUtc = model.RegistrationOpens is { } opens ? await _localClock.ToUtcLenientAsync(DateTime.SpecifyKind(opens, DateTimeKind.Unspecified)) : (DateTime?)null;
        var closesUtc = model.RegistrationCloses is { } closes ? await _localClock.ToUtcLenientAsync(DateTime.SpecifyKind(closes, DateTimeKind.Unspecified)) : (DateTime?)null;

        if (opensUtc is not null && closesUtc is not null && closesUtc <= opensUtc)
        {
            problems.Add(new ClassSessionProblem(nameof(model.RegistrationCloses), S["Registration must close after it opens."]));
        }

        return new ClassSessionCheck(problems, conversion.Meetings, meetingUrl, opensUtc, closesUtc);
    }

    private async Task<DateTime?> ToLocalAsync(DateTime? utc)
        => utc is { } value
            ? (await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)))).DateTime
            : null;

    private static string Name(IDictionary<string, string> names, string userId, string fallback)
        => !string.IsNullOrEmpty(userId) && names.TryGetValue(userId, out var name) ? name : fallback ?? userId;
}

internal sealed record ClassSessionCheck(IReadOnlyList<ClassSessionProblem> Problems, IReadOnlyList<SchedulingSessionMeeting> Meetings, string MeetingUrl, DateTime? OpensUtc, DateTime? ClosesUtc);

/// <summary>
/// A class item, or a session with its class item, loaded for a person who manages classes.
/// </summary>
/// <param name="ClassItem">The class item.</param>
/// <param name="Session">The session, when one was loaded.</param>
/// <param name="Found">Whether the class (or the session of a class) exists.</param>
/// <param name="Allowed">Whether the person may manage it.</param>
public sealed record ClassAdminLoad(ContentItem ClassItem, SchedulingSession Session, bool Found, bool Allowed);

/// <summary>
/// A problem with the values of a session editor.
/// </summary>
/// <param name="Key">The field, or empty for the whole session.</param>
/// <param name="Message">What is wrong.</param>
public sealed record ClassSessionProblem(string Key, LocalizedString Message);

/// <summary>
/// The roster of a session and its waitlist.
/// </summary>
/// <param name="Registrations">The registrations on the roster.</param>
/// <param name="Waitlist">The people waiting, in order.</param>
public sealed record ClassRoster(IReadOnlyList<ClassRosterRow> Registrations, IReadOnlyList<ClassWaitlistRow> Waitlist);

/// <summary>
/// What recording attendance did.
/// </summary>
/// <param name="Changed">How many registrations changed.</param>
/// <param name="MissingMinutes">How many partial attendances were not saved for want of minutes.</param>
public sealed record ClassAttendanceOutcome(int Changed, int MissingMinutes);

/// <summary>
/// What cancelling a session did.
/// </summary>
public enum ClassSessionCancelOutcome
{
    /// <summary>
    /// The session is cancelled, with its registrations and waitlist.
    /// </summary>
    Cancelled,

    /// <summary>
    /// No reason was given.
    /// </summary>
    ReasonRequired,

    /// <summary>
    /// The session was being changed; nothing was cancelled.
    /// </summary>
    Busy,
}
