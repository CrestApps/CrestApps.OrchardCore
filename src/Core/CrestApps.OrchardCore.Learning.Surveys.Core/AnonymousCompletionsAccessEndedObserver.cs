using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.Surveys.Core;

/// <summary>
/// Records, when an enrollment expires (the Learning upkeep ends access whose end passed) and on every upkeep run while it
/// expired recently, the anonymous surveys and quizzes of the course the learner completed without their request (at a
/// deadline near or after the end of access), which their next visit would have recorded (<see cref="AnonymousCourseSurveyCompletions.CatchUpEndedAccessAsync"/>). The service is
/// resolved when the event arrives, because it records progress, whose service notifies the enrollment observers.
/// </summary>
public sealed class AnonymousCompletionsAccessEndedObserver : IEnrollmentObserver
{
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="AnonymousCompletionsAccessEndedObserver"/> class.
    /// </summary>
    /// <param name="services">The services.</param>
    public AnonymousCompletionsAccessEndedObserver(IServiceProvider services)
    {
        _services = services;
    }

    /// <inheritdoc />
    public async Task StatusChangedAsync(Enrollment enrollment, EnrollmentStatus previous, CancellationToken cancellationToken = default)
    {
        if (enrollment?.Status != EnrollmentStatus.Expired || previous == EnrollmentStatus.Expired)
        {
            return;
        }

        await _services.GetRequiredService<AnonymousCourseSurveyCompletions>().CatchUpEndedAccessAsync(enrollment, cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The deadline task may submit an attempt after the upkeep expired the enrollment, so the catch-up runs again on every
    /// upkeep run while the enrollment expired recently.
    /// </remarks>
    public async Task RecentlyExpiredAsync(Enrollment enrollment, CancellationToken cancellationToken = default)
    {
        if (enrollment?.Status != EnrollmentStatus.Expired)
        {
            return;
        }

        await _services.GetRequiredService<AnonymousCourseSurveyCompletions>().CatchUpEndedAccessAsync(enrollment, cancellationToken);
    }
}
