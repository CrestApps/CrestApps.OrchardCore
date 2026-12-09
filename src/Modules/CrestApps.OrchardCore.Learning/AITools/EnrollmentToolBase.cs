using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.AITools;

/// <summary>
/// The base of the enrollment tools. They find an enrollment by its id or its number and check the permission the
/// Enrollments page checks on it: <see cref="LearningPermissions.ManageEnrollments"/> on the enrollment to change it,
/// which course staff (instructors and assistants) hold for their own courses.
/// </summary>
internal abstract class EnrollmentToolBase : LearningToolBase
{
    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <summary>
    /// Finds an enrollment by its id or its number.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="idOrNumber">The enrollment's id or number.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The enrollment, or <see langword="null"/>.</returns>
    protected static async Task<Enrollment> FindEnrollmentAsync(IServiceProvider services, string idOrNumber, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idOrNumber))
        {
            return null;
        }

        var store = services.GetRequiredService<IEnrollmentStore>();

        if (await store.FindByIdAsync(idOrNumber, cancellationToken) is { } enrollment)
        {
            return enrollment;
        }

        var (_, items) = await store.PageAsync(new EnrollmentQuery { Number = idOrNumber }, 1, 1, cancellationToken);

        return items.Count > 0 ? items[0] : null;
    }

    /// <summary>
    /// Finds the enrollment of the "enrollmentId" argument when the caller may change it.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services.</param>
    /// <param name="user">The caller.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The enrollment, or the refusal to give.</returns>
    protected static async Task<(Enrollment Enrollment, string Refusal)> FindManagedAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var id = Read(arguments, "enrollmentId");

        if (id is null)
        {
            return (null, "Nothing was changed: give the enrollmentId (the id or the number listEnrollments returns).");
        }

        var enrollment = await FindEnrollmentAsync(services, id, cancellationToken);

        if (enrollment is null)
        {
            return (null, $"Nothing was changed: no enrollment has the id or number '{id}'.");
        }

        if (!await IsAllowedAsync(services, user, LearningPermissions.ManageEnrollments, enrollment))
        {
            return (null, "Nothing was changed: the user may not manage this enrollment. It needs 'ManageEnrollments', or to teach or assist on its course.");
        }

        return (enrollment, null);
    }

    /// <summary>
    /// Gets the text of an enrollment error, as the Enrollments page shows it.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="errorCode">The error code.</param>
    /// <returns>The text.</returns>
    protected static string ErrorText(IServiceProvider services, string errorCode)
        => services.GetRequiredService<LearningRefusalText>().GetEnrollmentError(errorCode).Value;

    /// <summary>
    /// Gets the text of a progress refusal, as the Enrollments page shows it.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="code">The refusal code.</param>
    /// <returns>The text.</returns>
    protected static string RefusalText(IServiceProvider services, string code)
        => services.GetRequiredService<LearningRefusalText>().Get(code)?.Value ?? code;

    /// <summary>
    /// Describes an enrollment briefly, for a tool's answer.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The description.</returns>
    protected static async Task<object> SummarizeAsync(IServiceProvider services, Enrollment enrollment, CancellationToken cancellationToken)
    {
        var names = await NamesAsync(services, [enrollment.UserId], cancellationToken);
        var course = await services.GetRequiredService<ICourseStructureService>().GetCourseAsync(enrollment.CourseId);

        return new
        {
            id = enrollment.ItemId,
            number = enrollment.Number,
            learner = names.TryGetValue(enrollment.UserId ?? string.Empty, out var name) ? name : enrollment.UserId,
            course = course?.DisplayText ?? enrollment.Completion?.CourseTitle ?? enrollment.CourseId,
            courseId = enrollment.CourseId,
            status = enrollment.Status.ToString(),
            progressPercent = enrollment.ProgressPercent,
            due = await LocalAsync(services, enrollment.DueUtc),
            accessEnds = await LocalAsync(services, enrollment.AccessEndsUtc),
            completed = await LocalAsync(services, enrollment.CompletedUtc),
            needsReview = enrollment.NeedsReview,
        };
    }

    /// <summary>
    /// Writes the answer of a change made through <see cref="IEnrollmentService"/>.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="result">The service's result.</param>
    /// <param name="success">The message on success.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The answer.</returns>
    protected static async Task<object> AnswerAsync(IServiceProvider services, EnrollmentResult result, string success, CancellationToken cancellationToken)
    {
        if (!result.Succeeded)
        {
            return "Nothing was changed: " + ErrorText(services, result.ErrorCode);
        }

        return Json(new
        {
            message = success,
            enrollment = await SummarizeAsync(services, result.Enrollment, cancellationToken),
        });
    }
}
