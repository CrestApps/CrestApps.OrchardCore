namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// Says whether another person may be enrolled, for a reason outside the course, such as the limits of the site's plan. It is
/// asked before every new enrollment, before a person starts a learning path, and before a course can be paid for. Register one
/// with <c>services.AddEnrollmentGuard&lt;T&gt;()</c>.
/// </summary>
public interface IEnrollmentGuard
{
    /// <summary>
    /// Asks about one person.
    /// </summary>
    /// <param name="userId">The person to enroll, or <see langword="null"/> when it isn't known yet, as for seats.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why not, or <see langword="null"/> when the person may be enrolled.</returns>
    Task<EnrollmentRefusal> CheckAsync(string userId, CancellationToken cancellationToken = default);
}
