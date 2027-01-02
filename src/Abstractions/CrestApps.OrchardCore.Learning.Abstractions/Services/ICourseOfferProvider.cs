using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// Says whether a course page offers another way in than self enrollment, such as a price and a button to buy the course.
/// Modules that offer a course register one, so the page does not tell a visitor that only their organization can enroll
/// them next to a button that lets them in.
/// </summary>
public interface ICourseOfferProvider
{
    /// <summary>
    /// Says whether the course is offered to visitors on its page.
    /// </summary>
    /// <param name="course">The course content item.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the page shows how to get into the course.</returns>
    Task<bool> IsOfferedAsync(ContentItem course, CancellationToken cancellationToken = default);
}
