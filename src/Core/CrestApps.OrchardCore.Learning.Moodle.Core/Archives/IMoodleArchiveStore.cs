using CrestApps.Core.Services;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Archives;

/// <summary>
/// Keeps the archive.
/// </summary>
public interface IMoodleArchiveStore : ICatalog<MoodleArchiveItem>
{
    /// <summary>
    /// Lists items, the newest first.
    /// </summary>
    /// <param name="query">Which items.</param>
    /// <param name="skip">How many come before the page.</param>
    /// <param name="take">How many the page has.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many match, and those of the page.</returns>
    Task<(int Count, IReadOnlyList<MoodleArchiveItem> Items)> PageAsync(MoodleArchiveQuery query, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the courses with something in the archive, and the kinds of it.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Each course with each kind.</returns>
    Task<IReadOnlyList<(string CourseId, string Kind)>> GetCoursesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the items with a text a person wrote.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The items.</returns>
    Task<IReadOnlyList<MoodleArchiveItem>> FindByAuthorAsync(string userId, CancellationToken cancellationToken = default);
}
