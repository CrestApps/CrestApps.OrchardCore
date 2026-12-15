using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Learning.Classes.Models;
using CrestApps.OrchardCore.Learning.Classes.Services;
using CrestApps.OrchardCore.Learning.Classes.ViewModels;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Scheduling.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Classes.AITools;

/// <summary>
/// The base of the class staff tools: they act on a class or a session the caller may manage, as the class session
/// pages do (<see cref="ClassesAdminScope"/>: Manage learning classes, or course staff with Manage the courses you teach).
/// </summary>
internal abstract class ClassAdminToolBase : ClassToolBase
{
    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <summary>
    /// The refusal for a class the caller may not manage.
    /// </summary>
    protected const string NotAllowed = "Nothing was done: the user may not manage this class. It needs 'ManageLearningClasses', or to teach or assist on its course with 'ManageOwnCourses'.";

    /// <summary>
    /// Loads the session of the "sessionId" argument when the caller may manage its class.
    /// </summary>
    protected static async Task<(ClassAdminLoad Load, string Refusal)> LoadSessionAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user)
    {
        var sessionId = Read(arguments, "sessionId");
        var load = await services.GetRequiredService<ClassSessionAdmin>().LoadSessionAsync(user, sessionId);

        if (!load.Found)
        {
            return (load, $"Nothing was done: '{sessionId}' is not a session of a class.");
        }

        return load.Allowed ? (load, null) : (load, NotAllowed);
    }

    /// <summary>
    /// Describes a session for staff.
    /// </summary>
    protected static async Task<object> DescribeAsync(IServiceProvider services, ClassSessionRow row)
    {
        var session = row.Session;

        return new
        {
            sessionId = session.ItemId,
            title = session.Title,
            status = session.Status.ToString(),
            meetings = await MeetingsAsync(services, session),
            capacity = session.Capacity,
            taken = row.Taken,
            placesLeft = Math.Max(session.Capacity - row.Taken, 0),
            waiting = row.Waiting,
            location = session.Location,
            meetingUrl = session.MeetingUrl,
            registrationOpens = await LocalAsync(services, session.RegistrationOpensUtc),
            registrationCloses = await LocalAsync(services, session.RegistrationClosesUtc),
            waitlistMode = session.WaitlistMode.ToString(),
            offerHours = session.OfferHours,
        };
    }
}

/// <summary>
/// Lists the sessions of a class item, or of every class item of a course, as the class's Sessions page does.
/// </summary>
internal sealed class ListClassSessionsTool : ClassAdminToolBase
{
    public const string TheName = "listClassSessions";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the sessions of a class (an in-person or online course item), or of every class of a course: dates and meetings, capacity, places taken and left, people waiting, location, meeting link, registration window, waitlist mode and status. Only classes the user may manage are listed.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "classItemId": { "type": "string", "description": "The class item's id. Give this or courseId." },
            "courseId": { "type": "string", "description": "The course's id, to list the sessions of every class of the course." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var admin = services.GetRequiredService<ClassSessionAdmin>();
        var classItemIds = new List<string>();

        if (Read(arguments, "classItemId") is { } classItemId)
        {
            classItemIds.Add(classItemId);
        }
        else if (Read(arguments, "courseId") is { } courseId)
        {
            var courseStructure = services.GetRequiredService<ICourseStructureService>();
            var course = await courseStructure.GetCourseAsync(courseId);

            if (course is null)
            {
                return $"Nothing was listed: '{courseId}' is not a published course.";
            }

            classItemIds.AddRange((await courseStructure.GetOutlineAsync(course)).Entries
                .Where(entry => entry.Item.Has<ClassPart>())
                .Select(entry => entry.Item.ContentItemId));

            if (classItemIds.Count == 0)
            {
                return "Nothing was listed: the course has no class.";
            }
        }
        else
        {
            return "Nothing was listed: give the classItemId or the courseId.";
        }

        var classes = new List<object>();
        var refused = 0;

        foreach (var id in classItemIds)
        {
            var load = await admin.LoadClassAsync(user, id);

            if (!load.Found)
            {
                return $"Nothing was listed: '{id}' is not a class.";
            }

            if (!load.Allowed)
            {
                refused++;

                continue;
            }

            var sessions = new List<object>();

            foreach (var row in await admin.ListSessionsAsync(id))
            {
                sessions.Add(await DescribeAsync(services, row));
            }

            classes.Add(new { classItemId = id, title = load.ClassItem.DisplayText, sessions });
        }

        if (classes.Count == 0)
        {
            return NotAllowed;
        }

        return Json(new
        {
            timeZone = await TimeZoneAsync(services),
            classes,
            classesNotShown = refused,
        });
    }
}

/// <summary>
/// Shows a session's roster with each person's attendance and minutes, and its waitlist, as the Roster page does.
/// </summary>
internal sealed class GetClassSessionRosterTool : ClassAdminToolBase
{
    public const string TheName = "getClassSessionRoster";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Shows a class session's roster: each person with a place, their registration status, attendance, minutes attended and whether attendance can be marked, and the waitlist in order.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "sessionId": { "type": "string", "description": "The session's id (listClassSessions returns it)." }
          },
          "required": ["sessionId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (load, refusal) = await LoadSessionAsync(arguments, services, user);

        if (refusal is not null)
        {
            return refusal;
        }

        var roster = await services.GetRequiredService<ClassSessionAdmin>().GetRosterAsync(load.Session);

        return Json(new
        {
            sessionId = load.Session.ItemId,
            title = load.Session.Title,
            className = load.ClassItem.DisplayText,
            status = load.Session.Status.ToString(),
            totalMinutes = load.Session.TotalMinutes,
            timeZone = await TimeZoneAsync(services),
            meetings = await MeetingsAsync(services, load.Session),
            registrations = roster.Registrations.Select(row => new
            {
                registrationId = row.Appointment.ItemId,
                name = row.Name,
                status = row.Appointment.Status.ToString(),
                attendance = row.Appointment.Attendance.ToString(),
                minutesAttended = row.Appointment.MinutesAttended,
                canMark = row.CanMark,
            }),
            waitlist = roster.Waitlist.Select(row => new
            {
                position = row.Position,
                name = row.Name,
                status = row.Entry.Status.ToString(),
            }),
        });
    }
}

/// <summary>
/// Marks attendance and minutes for people on a session's roster, as the Roster page's form does; attending completes
/// the class for them.
/// </summary>
internal sealed class RecordClassAttendanceTool : ClassAdminToolBase
{
    public const string TheName = "recordClassAttendance";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Marks attendance on a class session's roster: Attended, Partial (with the minutes attended), Absent or Unmarked, by registration id or person. Attending completes the class item for that learner; partial attendance completes it only from the class's minimum minutes.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "sessionId": { "type": "string", "description": "The session's id." },
            "marks": {
              "type": "array",
              "description": "One mark per person.",
              "items": {
                "type": "object",
                "properties": {
                  "registrationId": { "type": "string", "description": "The registration id getClassSessionRoster returns. Give this or person." },
                  "person": { "type": "string", "description": "The learner's user name, e-mail or user id." },
                  "attendance": { "type": "string", "enum": ["Attended", "Partial", "Absent", "Unmarked"] },
                  "minutes": { "type": "integer", "description": "The minutes attended; required for Partial." }
                },
                "required": ["attendance"],
                "additionalProperties": false
              }
            }
          },
          "required": ["sessionId", "marks"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (load, refusal) = await LoadSessionAsync(arguments, services, user);

        if (refusal is not null)
        {
            return refusal;
        }

        if (load.Session.Status == SchedulingSessionStatus.Cancelled)
        {
            return "Nothing was marked: a cancelled session has no attendance to mark.";
        }

        var admin = services.GetRequiredService<ClassSessionAdmin>();
        var roster = await admin.GetRosterAsync(load.Session);
        var attendance = new Dictionary<string, AppointmentAttendance>(StringComparer.Ordinal);
        var minutes = new Dictionary<string, int?>(StringComparer.Ordinal);
        var unknown = new List<string>();

        foreach (var mark in ReadObjects(arguments, "marks") ?? [])
        {
            var registrationId = Text(mark, "registrationId");
            var person = Text(mark, "person");
            var appointment = registrationId is not null
                ? roster.Registrations.FirstOrDefault(row => row.Appointment.ItemId == registrationId)?.Appointment
                : null;

            if (appointment is null && person is not null)
            {
                var found = await FindPersonAsync(services, person, cancellationToken);

                appointment = found is null ? null : roster.Registrations.FirstOrDefault(row => row.Appointment.UserId == found.UserId)?.Appointment;
            }

            if (appointment is null || !Enum.TryParse<AppointmentAttendance>(Text(mark, "attendance"), ignoreCase: true, out var value))
            {
                unknown.Add(registrationId ?? person ?? "?");

                continue;
            }

            attendance[appointment.ItemId] = value;
            minutes[appointment.ItemId] = int.TryParse(Text(mark, "minutes"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) ? count : null;
        }

        if (attendance.Count == 0)
        {
            return "Nothing was marked: no mark names a person on the roster with Attended, Partial, Absent or Unmarked.";
        }

        var outcome = await admin.RecordAttendanceAsync(load.Session, attendance, minutes, UserIdOf(user));

        return Json(new
        {
            message = outcome.Changed == 0 ? "Nothing changed in the attendance." : $"The attendance of {outcome.Changed} learner(s) was saved.",
            changed = outcome.Changed,
            partialWithoutMinutes = outcome.MissingMinutes,
            notOnRoster = unknown,
        });
    }
}

/// <summary>
/// Adds a session to a class or changes one, as the session editor does: meetings, capacity, location or meeting link,
/// registration window and waitlist. Moving a booked session tells its learners.
/// </summary>
internal sealed class SaveClassSessionTool : ClassAdminToolBase
{
    public const string TheName = "saveClassSession";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Adds a session to a class (give classItemId) or changes one (give sessionId; what you leave out stays): title, meetings (each a date with a start and end time in the user's time zone), capacity, location or meeting link, when registration opens and closes, the waitlist mode and how long an offered place is held. Moving a booked session tells its learners.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "sessionId": { "type": "string", "description": "The session to change." },
            "classItemId": { "type": "string", "description": "The class to add a session to." },
            "title": { "type": "string" },
            "meetings": {
              "type": "array",
              "description": "Replaces the meetings. Times are in the user's time zone.",
              "items": {
                "type": "object",
                "properties": {
                  "date": { "type": "string", "description": "yyyy-MM-dd" },
                  "start": { "type": "string", "description": "HH:mm" },
                  "end": { "type": "string", "description": "HH:mm" },
                  "endDate": { "type": "string", "description": "Optional. yyyy-MM-dd, for a meeting that ends on a later day." }
                },
                "required": ["date", "start", "end"],
                "additionalProperties": false
              }
            },
            "capacity": { "type": "integer", "description": "The number of places, at least 1." },
            "location": { "type": "string" },
            "meetingUrl": { "type": "string", "description": "A full https:// link." },
            "registrationOpens": { "type": "string", "description": "yyyy-MM-ddTHH:mm in the user's time zone; empty clears it." },
            "registrationCloses": { "type": "string", "description": "yyyy-MM-ddTHH:mm in the user's time zone; empty clears it (registration then closes at the start)." },
            "waitlistMode": { "type": "string", "enum": ["None", "Notify", "AutoPromote"] },
            "offerHours": { "type": "integer", "description": "How many hours an offered place is held." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var admin = services.GetRequiredService<ClassSessionAdmin>();
        ClassAdminLoad load;
        ClassSessionEditViewModel model;
        SchedulingSession session;

        if (Read(arguments, "sessionId") is not null)
        {
            string refusal;
            (load, refusal) = await LoadSessionAsync(arguments, services, user);

            if (refusal is not null)
            {
                return refusal;
            }

            if (load.Session.Status == SchedulingSessionStatus.Cancelled)
            {
                return "Nothing was saved: a cancelled session cannot be changed.";
            }

            session = load.Session;
            model = await admin.EditorForAsync(session);
        }
        else if (Read(arguments, "classItemId") is { } classItemId)
        {
            load = await admin.LoadClassAsync(user, classItemId);

            if (!load.Found)
            {
                return $"Nothing was saved: '{classItemId}' is not a class.";
            }

            if (!load.Allowed)
            {
                return NotAllowed;
            }

            session = ClassSessionAdmin.NewSession(load.ClassItem);
            model = ClassSessionAdmin.NewEditor(load.ClassItem);
        }
        else
        {
            return "Nothing was saved: give the sessionId to change a session, or the classItemId to add one.";
        }

        var problem = await ApplyAsync(arguments, services, model);

        if (problem is not null)
        {
            return "Nothing was saved: " + problem;
        }

        var created = string.IsNullOrEmpty(session.ItemId);
        var problems = await admin.SaveAsync(load.ClassItem, session, model, UserIdOf(user));

        if (problems.Count > 0)
        {
            return "Nothing was saved: " + string.Join(" ", problems.Select(item => item.Message.Value));
        }

        var row = (await admin.ListSessionsAsync(load.ClassItem.ContentItemId)).FirstOrDefault(candidate => candidate.Session.ItemId == session.ItemId)
            ?? new ClassSessionRow { Session = session };

        return Json(new
        {
            message = created ? "The session was added." : "The session was saved. Learners with a place are told when its times change.",
            timeZone = await TimeZoneAsync(services),
            session = await DescribeAsync(services, row),
        });
    }

    // Puts the given arguments on the editor; what is left out keeps its value.
    private static async Task<string> ApplyAsync(AIFunctionArguments arguments, IServiceProvider services, ClassSessionEditViewModel model)
    {
        if (Read(arguments, "title") is { } title)
        {
            model.Title = title;
        }

        if (ReadObjects(arguments, "meetings") is { } meetings)
        {
            model.Meetings = [];

            foreach (var meeting in meetings)
            {
                if (!TryDay(Text(meeting, "date"), out var date) ||
                    !TryTime(Text(meeting, "start"), out var start) ||
                    !TryTime(Text(meeting, "end"), out var end))
                {
                    return "each meeting needs a date (yyyy-MM-dd), a start and an end (HH:mm).";
                }

                DateTime? endDate = null;

                if (Text(meeting, "endDate") is { } endText)
                {
                    if (!TryDay(endText, out var parsed))
                    {
                        return "write a meeting's endDate as yyyy-MM-dd.";
                    }

                    endDate = parsed;
                }

                model.Meetings.Add(new ClassMeetingRow { Date = date, Start = start, End = end, EndDate = endDate });
            }
        }

        if (arguments.ContainsKey("capacity"))
        {
            if (ReadInt(arguments, "capacity") is not { } capacity)
            {
                return "the capacity must be a whole number.";
            }

            model.Capacity = capacity;
        }

        if (arguments.ContainsKey("location"))
        {
            model.Location = Read(arguments, "location");
        }

        if (arguments.ContainsKey("meetingUrl"))
        {
            model.MeetingUrl = Read(arguments, "meetingUrl");
        }

        foreach (var (name, set) in new (string, Action<DateTime?>)[]
        {
            ("registrationOpens", value => model.RegistrationOpens = value),
            ("registrationCloses", value => model.RegistrationCloses = value),
        })
        {
            if (!arguments.ContainsKey(name))
            {
                continue;
            }

            var text = Read(arguments, name);

            if (text is null)
            {
                set(null);
            }
            else if (await services.GetRequiredService<ILocalClock>().ReadTimeAsync(text) is { } time)
            {
                set(time.Local);
            }
            else
            {
                return $"write {name} as yyyy-MM-ddTHH:mm.";
            }
        }

        if (Read(arguments, "waitlistMode") is { } mode)
        {
            if (!Enum.TryParse<SchedulingWaitlistMode>(mode, ignoreCase: true, out var waitlistMode))
            {
                return "the waitlist mode is None, Notify or AutoPromote.";
            }

            model.WaitlistMode = waitlistMode;
        }

        if (arguments.ContainsKey("offerHours"))
        {
            if (ReadInt(arguments, "offerHours") is not { } hours)
            {
                return "offerHours must be a whole number.";
            }

            model.OfferHours = hours;
        }

        return null;
    }

    private static bool TryDay(string text, out DateTime day)
        => DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);

    private static bool TryTime(string text, out TimeSpan time)
        => TimeSpan.TryParseExact(text, ["h\\:mm", "hh\\:mm"], CultureInfo.InvariantCulture, out time);
}

/// <summary>
/// Cancels a session with a reason, as the Cancel session page does: its registrations and waitlist are cancelled and
/// its learners told why.
/// </summary>
internal sealed class CancelClassSessionTool : ClassAdminToolBase
{
    public const string TheName = "cancelClassSession";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Cancels a class session with a reason: its registrations and waitlist are cancelled and each learner with a place is told the reason. It cannot be undone.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "sessionId": { "type": "string", "description": "The session's id." },
            "reason": { "type": "string", "description": "Why the session is cancelled; the learners are told." }
          },
          "required": ["sessionId", "reason"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (load, refusal) = await LoadSessionAsync(arguments, services, user);

        if (refusal is not null)
        {
            return refusal;
        }

        if (load.Session.Status == SchedulingSessionStatus.Cancelled)
        {
            return "Nothing was done: the session is already cancelled.";
        }

        var taken = await services.GetRequiredService<ClassSessionAdmin>().CountTakenAsync(load.Session);

        return await services.GetRequiredService<ClassSessionAdmin>().CancelAsync(load.Session, Read(arguments, "reason"), UserIdOf(user)) switch
        {
            ClassSessionCancelOutcome.ReasonRequired => "Nothing was done: say why the session is cancelled. The learners are told.",
            ClassSessionCancelOutcome.Busy => "Nothing was done: the session is busy. Try again in a moment.",
            _ => Json(new
            {
                message = "The session was cancelled, with its registrations and waitlist. Its learners are told why.",
                sessionId = load.Session.ItemId,
                placesThatWereTaken = taken,
            }),
        };
    }
}
