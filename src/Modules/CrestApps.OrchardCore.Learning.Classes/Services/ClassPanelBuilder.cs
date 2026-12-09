using CrestApps.OrchardCore.Learning.Classes.Models;
using CrestApps.OrchardCore.Learning.Classes.ViewModels;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Classes.Services;

/// <summary>
/// Builds what a learner sees of a class, for the class panel of the player and the learner's class AI tools alike: the
/// learner's own enrollment and place, whether they may give it up, and the upcoming sessions with the places left, the
/// registration window and whether the learner may register.
/// </summary>
public sealed class ClassPanelBuilder
{
    private readonly ClassLearnerResolver _learnerResolver;
    private readonly IClassRegistrationService _registrations;
    private readonly ISchedulingSessionService _sessions;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="ClassPanelBuilder"/> class.
    /// </summary>
    public ClassPanelBuilder(
        ClassLearnerResolver learnerResolver,
        IClassRegistrationService registrations,
        ISchedulingSessionService sessions,
        IClock clock)
    {
        _learnerResolver = learnerResolver;
        _registrations = registrations;
        _sessions = sessions;
        _clock = clock;
    }

    /// <summary>
    /// Fills the panel of a class item for a learner.
    /// </summary>
    /// <param name="model">The panel to fill.</param>
    /// <param name="userId">The learner, or <see langword="null"/> when nobody is signed in.</param>
    /// <param name="classItem">The class item.</param>
    /// <returns>The learner the panel is for, or <see langword="null"/>.</returns>
    public async Task<ClassLearner> FillAsync(ClassPanelViewModel model, string userId, ContentItem classItem)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(classItem);

        var learner = await _learnerResolver.ResolveAsync(userId, classItem);
        var now = _clock.UtcNow;

        model.ClassItemId = classItem.ContentItemId;
        model.Part = classItem.Get<ClassPart>(nameof(ClassPart));
        model.SignedIn = !string.IsNullOrEmpty(userId);
        model.CourseId = learner?.CourseId;
        model.Enrolled = learner?.Enrollment is not null;
        model.EnrollmentActive = learner?.Enrollment?.Status == EnrollmentStatus.Active;

        if (learner?.Enrollment is not null)
        {
            model.Registration = await _registrations.FindAsync(learner.Enrollment.ItemId, model.ClassItemId);
            model.CanGiveUp = model.Registration is { } registration &&
                (registration.IsWaiting ||
                    (registration.Appointment?.Status is AppointmentStatus.Held or AppointmentStatus.Requested or AppointmentStatus.Confirmed &&
                        DateTime.SpecifyKind(registration.Session.StartUtc, DateTimeKind.Utc) > now));
        }

        foreach (var session in await _registrations.ListSessionsAsync(model.ClassItemId))
        {
            if (DateTime.SpecifyKind(session.EndUtc, DateTimeKind.Utc) <= now && session.ItemId != model.Registration?.Session?.ItemId)
            {
                continue;
            }

            var placesLeft = Math.Max(session.Capacity - await _sessions.CountTakenAsync(session.ItemId), 0);
            var window = Window(session, now);

            model.Sessions.Add(new ClassPanelSession
            {
                Session = session,
                PlacesLeft = placesLeft,
                Window = window,
                CanRegister = model.EnrollmentActive &&
                    (model.Registration is null || (model.Registration.CanRegisterAgain && model.Registration.Session?.ItemId != session.ItemId)) &&
                    window == ClassRegistrationWindow.Open &&
                    (placesLeft > 0 || session.WaitlistMode != SchedulingWaitlistMode.None),
            });
        }

        return learner;
    }

    private static ClassRegistrationWindow Window(SchedulingSession session, DateTime now)
    {
        if (session.RegistrationOpensUtc is { } opens && now < DateTime.SpecifyKind(opens, DateTimeKind.Utc))
        {
            return ClassRegistrationWindow.NotYetOpen;
        }

        var closes = session.RegistrationClosesUtc ?? session.StartUtc;

        return now >= DateTime.SpecifyKind(closes, DateTimeKind.Utc)
            ? ClassRegistrationWindow.Closed
            : ClassRegistrationWindow.Open;
    }
}
