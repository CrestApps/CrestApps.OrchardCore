using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Packages.Core.Services;
using CrestApps.OrchardCore.Learning.Packages.Models;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Packages.Services;

/// <summary>
/// The outcome of importing a package into a course item.
/// </summary>
/// <param name="Result">The importer's result.</param>
/// <param name="Error">Why nothing was imported, or <see langword="null"/>.</param>
public sealed record PackageItemImportOutcome(PackageImportResult Result, string Error)
{
    /// <summary>
    /// Gets whether the package was imported.
    /// </summary>
    public bool Succeeded => Error is null;
}

/// <summary>
/// Imports a SCORM, cmi5 or IMS content package into a package course item, for the upload page and the
/// importLearningPackage AI tool alike: the package is read and stored by <see cref="LearningPackageImporter"/> (which
/// keeps to the size limit), then the item's draft gets the package and the completion mode a package without a
/// run-time API needs. The item is saved as a draft for an author to publish.
/// </summary>
public sealed class LearningPackageItemImport
{
    private readonly IContentManager _contentManager;
    private readonly LearningPackageImporter _importer;
    private readonly PackageImportErrorText _errorText;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearningPackageItemImport"/> class.
    /// </summary>
    public LearningPackageItemImport(
        IContentManager contentManager,
        LearningPackageImporter importer,
        PackageImportErrorText errorText,
        IClock clock)
    {
        _contentManager = contentManager;
        _importer = importer;
        _errorText = errorText;
        _clock = clock;
    }

    /// <summary>
    /// Imports a package into a course item's draft.
    /// </summary>
    /// <param name="item">The package course item (its latest version).</param>
    /// <param name="fileName">The package's file name.</param>
    /// <param name="content">The package's content.</param>
    /// <param name="actor">The user id of the person importing.</param>
    /// <param name="cancellationToken">A token to cancel the import.</param>
    /// <returns>The outcome.</returns>
    public async Task<PackageItemImportOutcome> ImportAsync(ContentItem item, string fileName, Stream content, string actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(content);

        var result = await _importer.ImportAsync(fileName, content, cancellationToken);

        if (!result.Succeeded)
        {
            return new PackageItemImportOutcome(result, _errorText.Get(result).Value);
        }

        var draft = await _contentManager.GetAsync(item.ContentItemId, VersionOptions.DraftRequired);

        draft.Alter<LearningPackagePart>(part => result.ApplyTo(part, Path.GetFileName(fileName), actor, _clock.UtcNow));

        // A package with no run-time API reports nothing, so its item completes when the learner opens it.
        if (PackageImportResult.CompletionModeFor(result.Manifest?.Standard) is { } completionMode)
        {
            draft.Alter<CourseItemPart>(part => part.CompletionMode = completionMode);
        }

        await _contentManager.UpdateAsync(draft);
        await _contentManager.SaveDraftAsync(draft);

        return new PackageItemImportOutcome(result, null);
    }
}
