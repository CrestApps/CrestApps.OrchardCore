using CrestApps.OrchardCore.Learning.Packages.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.CoursePackages;

/// <summary>
/// Finds the packages of course items.
/// </summary>
internal sealed class MoodlePackageItems
{
    private readonly IContentManager _contentManager;
    private readonly Dictionary<string, LearningPackagePart> _packages = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodlePackageItems"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    public MoodlePackageItems(IContentManager contentManager)
    {
        _contentManager = contentManager;
    }

    /// <summary>
    /// Finds the package of a course item.
    /// </summary>
    /// <param name="itemId">The course item.</param>
    /// <returns>The package, or <see langword="null"/> when it has none.</returns>
    public async Task<LearningPackagePart> FindAsync(string itemId)
    {
        if (string.IsNullOrEmpty(itemId))
        {
            return null;
        }

        if (!_packages.TryGetValue(itemId, out var package))
        {
            var item = await _contentManager.GetAsync(itemId, VersionOptions.Latest);

            _packages[itemId] = package = item is not null && item.TryGet<LearningPackagePart>(out var part) && !string.IsNullOrEmpty(part.PackageFileId) ? part : null;
        }

        return package;
    }
}
