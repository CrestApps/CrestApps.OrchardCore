using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Staff.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.AI;

/// <summary>
/// An enrollment AI tool. Its registration says who may call it.
/// </summary>
internal abstract class LearningAIToolBase : SignedInAITool
{
    /// <summary>
    /// The day formats the schemas name.
    /// </summary>
    protected const string DeadlineFormats = "yyyy-MM-dd for the end of that day, or yyyy-MM-ddTHH:mm, in the user's time zone";

    /// <summary>
    /// Describes enrollments, with the names of the learners and courses and times in the user's time zone.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="enrollments">The enrollments.</param>
    /// <returns>The values to write.</returns>
    protected static async Task<List<object>> DescribeAsync(IServiceProvider services, IReadOnlyCollection<Enrollment> enrollments)
    {
        var clock = services.GetRequiredService<ILocalClock>();
        var now = services.GetRequiredService<IClock>().UtcNow;
        var courses = services.GetRequiredService<ICourseStructureService>();
        var people = (await services.GetRequiredService<PersonLookup>().GetPeopleAsync(enrollments.Select(enrollment => enrollment.UserId))).ToDictionary(person => person.UserId, StringComparer.Ordinal);
        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        var described = new List<object>();

        foreach (var enrollment in enrollments)
        {
            if (!titles.TryGetValue(enrollment.CourseId, out var title))
            {
                titles[enrollment.CourseId] = title = (await courses.GetCourseAsync(enrollment.CourseId))?.DisplayText;
            }

            var learner = people.GetValueOrDefault(enrollment.UserId ?? string.Empty);

            described.Add(new
            {
                id = enrollment.ItemId,
                number = enrollment.Number,
                person = learner is null ? enrollment.UserId : string.IsNullOrWhiteSpace(learner.DisplayName) ? learner.UserName : learner.DisplayName,
                userName = learner?.UserName,
                course = title ?? enrollment.Completion?.CourseTitle ?? enrollment.CourseId,
                courseId = enrollment.CourseId,
                status = enrollment.Status.ToString(),
                progressPercent = enrollment.ProgressPercent,
                due = await AIModuleTools.ToLocalAsync(clock, enrollment.DueUtc),
                overdue = enrollment.Status == EnrollmentStatus.Active && enrollment.DueUtc < now ? true : (bool?)null,
                accessEnds = await AIModuleTools.ToLocalAsync(clock, enrollment.AccessEndsUtc),
                enrolled = await AIModuleTools.ToLocalAsync(clock, enrollment.CreatedUtc),
                completed = await AIModuleTools.ToLocalAsync(clock, enrollment.CompletedUtc),
                grade = enrollment.Grade,
                passed = enrollment.Passed,
                needsReview = enrollment.NeedsReview ? true : (bool?)null,
            });
        }

        return described;
    }

    /// <summary>
    /// Says why the enrollment service refused, in words that fit a tool.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="code">The error code.</param>
    /// <returns>The sentence.</returns>
    protected static string ErrorText(IServiceProvider services, string code)
        => code == EnrollmentErrors.PrerequisitesNotMet
            ? "They don't meet the course's prerequisites (courses, certifications or skills). Enroll them with ignorePrerequisites only when the user says so."
            : services.GetRequiredService<LearningRefusalText>().GetEnrollmentError(code).Value;
}
