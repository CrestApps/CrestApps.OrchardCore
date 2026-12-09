using CrestApps.OrchardCore.Scheduling.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Classes.Services;

/// <summary>
/// The texts a learner is told about their place in a class, for the class panel's forms and the learner's class AI
/// tools alike.
/// </summary>
public sealed class ClassRegistrationText
{
    /// <summary>
    /// The reason kept on a place the learner gave up.
    /// </summary>
    public const string GivenUpReason = "Given up by the learner.";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ClassRegistrationText"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ClassRegistrationText(IStringLocalizer<ClassRegistrationText> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the text of a registration refusal.
    /// </summary>
    /// <param name="error">The error code (<see cref="ClassRegistrationErrors"/>).</param>
    /// <returns>The text.</returns>
    public LocalizedString Error(string error)
        => error switch
        {
            ClassRegistrationErrors.EnrollmentNotFound => S["You are not enrolled in the course of this class."],
            ClassRegistrationErrors.EnrollmentNotActive => S["Your enrollment in this course is not active, so you cannot change your place in a class."],
            ClassRegistrationErrors.NotAClassOfTheCourse => S["This class is not part of your course."],
            ClassRegistrationErrors.SessionNotFound => S["The session was not found or was cancelled."],
            ClassRegistrationErrors.AlreadyRegistered => S["You already have a place in another session of this class. Give it up first."],
            ClassRegistrationErrors.NotRegistered => S["You have no place in this class."],
            ClassRegistrationErrors.NoOffer => S["You have no offered place to accept. The offer may have run out."],
            ClassRegistrationErrors.Busy => S["Your place in this class is being changed. Try again in a moment."],
            ClassRegistrationErrors.NoAccess => S["Your access to this course has ended, so you cannot register for a session."],
            ClassRegistrationErrors.NotAvailableYet => S["This class is not open to you yet. Complete the items it waits for first."],
            ClassRegistrationErrors.SessionStarted => S["The session has started, so your place can no longer be given up."],
            _ => new LocalizedString(error ?? string.Empty, error ?? string.Empty),
        };

    /// <summary>
    /// Gets the text of a learner who is not enrolled in the course of the class.
    /// </summary>
    /// <returns>The text.</returns>
    public LocalizedString NotEnrolled()
        => S["You are not enrolled in the course of this class."];

    /// <summary>
    /// Gets the text of a registration that worked: a place, a request staff confirm, or a waitlist place.
    /// </summary>
    /// <param name="result">The registration's result.</param>
    /// <returns>The text.</returns>
    public LocalizedString Registered(ClassRegistrationResult result)
        => result?.Registration?.IsWaiting == true
            ? S["The session is full, so you are on its waitlist. You are told when a place is free."]
            : result?.Registration?.Appointment?.Status == AppointmentStatus.Requested
                ? S["You asked for a place in the session. Someone confirms it soon."]
                : S["You have a place in the session."];

    /// <summary>
    /// Gets the text of an accepted offer.
    /// </summary>
    /// <returns>The text.</returns>
    public LocalizedString Accepted()
        => S["You accepted the place in the session."];

    /// <summary>
    /// Gets the text of a place given up.
    /// </summary>
    /// <returns>The text.</returns>
    public LocalizedString GaveUp()
        => S["You gave up your place."];
}
