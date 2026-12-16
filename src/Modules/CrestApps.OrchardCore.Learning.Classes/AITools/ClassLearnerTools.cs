using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Classes.Models;
using CrestApps.OrchardCore.Learning.Classes.Services;
using CrestApps.OrchardCore.Learning.Classes.ViewModels;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Scheduling.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Classes.AITools;

/// <summary>
/// The base of the learner's class tools: they act only for the signed-in learner, on their own enrollment in the course
/// of the class, found from the class item and never taken from the arguments, as the class panel's forms do.
/// </summary>
internal abstract class ClassLearnerToolBase : ClassToolBase
{
    /// <inheritdoc />
    protected override Permission Permission => LearningPermissions.AccessLearning;

    /// <summary>
    /// Runs a change of the learner's place in a class through <see cref="IClassRegistrationService"/>.
    /// </summary>
    protected static async Task<object> ChangeAsync(
        AIFunctionArguments arguments,
        IServiceProvider services,
        ClaimsPrincipal user,
        Func<IClassRegistrationService, string, string, Task<ClassRegistrationResult>> change,
        Func<ClassRegistrationText, ClassRegistrationResult, string> success)
    {
        var classItemId = Read(arguments, "classItemId");
        var userId = UserIdOf(user);
        var learner = await services.GetRequiredService<ClassLearnerResolver>().ResolveAsync(userId, classItemId);
        var text = services.GetRequiredService<ClassRegistrationText>();

        if (learner is null)
        {
            return $"Nothing was done: '{classItemId}' is not a class.";
        }

        if (learner.Enrollment is null)
        {
            return "Nothing was done: " + text.NotEnrolled().Value;
        }

        var result = await change(services.GetRequiredService<IClassRegistrationService>(), learner.Enrollment.ItemId, userId);

        if (!result.Succeeded)
        {
            return "Nothing was done: " + text.Error(result.Error).Value;
        }

        return Json(new
        {
            message = success(text, result),
            place = result.Registration is null ? null : await DescribePlaceAsync(services, result.Registration),
        });
    }

    /// <summary>
    /// Describes the learner's own place in a class.
    /// </summary>
    protected static async Task<object> DescribePlaceAsync(IServiceProvider services, ClassRegistration registration)
    {
        if (registration?.Session is null)
        {
            return null;
        }

        return new
        {
            sessionId = registration.Session.ItemId,
            title = registration.Session.Title,
            state = registration.IsWaiting
                ? "Waiting"
                : registration.IsOffered
                    ? "Offered"
                    : registration.Appointment?.Status.ToString(),
            offerHeldUntil = registration.IsOffered ? await LocalAsync(services, registration.Appointment.HoldExpiresUtc) : null,
            meetings = await MeetingsAsync(services, registration.Session),
            location = registration.Session.Location,
            // As on the class page, the link shows once the place is confirmed.
            meetingUrl = registration.Appointment?.Status == AppointmentStatus.Confirmed ? registration.Session.MeetingUrl : null,
        };
    }
}

/// <summary>
/// For the learner: the sessions of a class of their course, with places left, the registration window, and their own
/// place, as the class panel of the player shows them.
/// </summary>
internal sealed class ListMyClassSessionsTool : ClassLearnerToolBase
{
    public const string TheName = "listMyClassSessions";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "For the signed-in learner: the upcoming sessions of a class of their course (or of every class of a course), with meetings, location, places left, whether registration is open and whether they can register, plus their own place (with a place, asked, offered from the waitlist, or waiting) and whether they can give it up.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "classItemId": { "type": "string", "description": "The class item's id. Give this or courseId." },
            "courseId": { "type": "string", "description": "The course's id, for every class of the course." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var contentManager = services.GetRequiredService<IContentManager>();
        var classItems = new List<ContentItem>();

        if (Read(arguments, "classItemId") is { } classItemId)
        {
            var item = await contentManager.GetAsync(classItemId, VersionOptions.Published);

            if (item is null || !item.Has<ClassPart>())
            {
                return $"Nothing was found: '{classItemId}' is not a class.";
            }

            classItems.Add(item);
        }
        else if (Read(arguments, "courseId") is { } courseId)
        {
            var courseStructure = services.GetRequiredService<ICourseStructureService>();
            var course = await courseStructure.GetCourseAsync(courseId);

            if (course is null)
            {
                return "Nothing was found: the course is not available.";
            }

            classItems.AddRange((await courseStructure.GetOutlineAsync(course)).Entries.Select(entry => entry.Item).Where(item => item.Has<ClassPart>()));
        }
        else
        {
            return "Nothing was found: give the classItemId or the courseId.";
        }

        var builder = services.GetRequiredService<ClassPanelBuilder>();
        var classes = new List<object>();

        foreach (var classItem in classItems)
        {
            var panel = new ClassPanelViewModel();
            var learner = await builder.FillAsync(panel, UserIdOf(user), classItem);

            // Only a class of the learner's own course is shown, as the player shows it only to its learners.
            if (learner?.Enrollment is null)
            {
                continue;
            }

            var sessions = new List<object>();

            foreach (var row in panel.Sessions)
            {
                sessions.Add(new
                {
                    sessionId = row.Session.ItemId,
                    title = row.Session.Title,
                    meetings = await MeetingsAsync(services, row.Session),
                    location = row.Session.Location,
                    placesLeft = row.PlacesLeft,
                    registration = row.Window.ToString(),
                    registrationOpens = await LocalAsync(services, row.Session.RegistrationOpensUtc),
                    registrationCloses = await LocalAsync(services, row.Session.RegistrationClosesUtc ?? row.Session.StartUtc),
                    hasWaitlist = row.Session.WaitlistMode != SchedulingWaitlistMode.None,
                    canRegister = row.CanRegister,
                });
            }

            classes.Add(new
            {
                classItemId = classItem.ContentItemId,
                title = classItem.DisplayText,
                enrollmentActive = panel.EnrollmentActive,
                myPlace = await DescribePlaceAsync(services, panel.Registration),
                canGiveUp = panel.CanGiveUp,
                sessions,
            });
        }

        if (classes.Count == 0)
        {
            return "Nothing was found: the learner is not enrolled in the course of this class.";
        }

        return Json(new
        {
            timeZone = await TimeZoneAsync(services),
            classes,
        });
    }
}

/// <summary>
/// For the learner: registers for a session of a class, or joins its waitlist when it is full, as the class panel's
/// Register button does.
/// </summary>
internal sealed class RegisterMeForClassSessionTool : ClassLearnerToolBase
{
    public const string TheName = "registerMeForClassSession";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Registers the signed-in learner for a session of a class of their course, or puts them on its waitlist when it is full. A learner has one place per class: they give up the other first.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "classItemId": { "type": "string", "description": "The class item's id." },
            "sessionId": { "type": "string", "description": "The session's id (listMyClassSessions returns it)." }
          },
          "required": ["classItemId", "sessionId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var classItemId = Read(arguments, "classItemId");
        var sessionId = Read(arguments, "sessionId");

        return ChangeAsync(
            arguments,
            services,
            user,
            (registrations, enrollmentId, userId) => registrations.RegisterAsync(enrollmentId, classItemId, sessionId, userId, cancellationToken),
            (text, result) => text.Registered(result).Value);
    }
}

/// <summary>
/// For the learner: accepts a place offered from a class's waitlist, as the class panel's Accept button does.
/// </summary>
internal sealed class AcceptMyClassPlaceTool : ClassLearnerToolBase
{
    public const string TheName = "acceptMyClassPlace";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Accepts the place in a class session that was offered to the signed-in learner from the waitlist, while the offer holds.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "classItemId": { "type": "string", "description": "The class item's id." }
          },
          "required": ["classItemId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var classItemId = Read(arguments, "classItemId");

        return ChangeAsync(
            arguments,
            services,
            user,
            (registrations, enrollmentId, userId) => registrations.AcceptOfferAsync(enrollmentId, classItemId, userId, cancellationToken),
            (text, _) => text.Accepted().Value);
    }
}

/// <summary>
/// For the learner: gives up their place or waitlist spot in a class, as the class panel's Give up button does.
/// </summary>
internal sealed class CancelMyClassRegistrationTool : ClassLearnerToolBase
{
    public const string TheName = "cancelMyClassRegistration";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Gives up the signed-in learner's place, or their waitlist spot, in a class; the place goes to the next person waiting. A place cannot be given up once the session has started.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "classItemId": { "type": "string", "description": "The class item's id." }
          },
          "required": ["classItemId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var classItemId = Read(arguments, "classItemId");

        return ChangeAsync(
            arguments,
            services,
            user,
            (registrations, enrollmentId, userId) => registrations.CancelAsync(enrollmentId, classItemId, ClassRegistrationText.GivenUpReason, userId, cancellationToken),
            (text, _) => text.GaveUp().Value);
    }
}
