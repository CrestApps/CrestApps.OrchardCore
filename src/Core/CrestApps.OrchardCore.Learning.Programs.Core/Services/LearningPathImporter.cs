using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Learning.Services;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Programs.Core.Services;

/// <summary>
/// Writes progress past the observers and the enrollments of a path.
/// </summary>
internal sealed class LearningPathImporter : ILearningPathImporter
{
    private readonly LearningPathProgressStore _store;
    private readonly IEnrollmentStore _enrollments;
    private readonly IContentManager _contentManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearningPathImporter"/> class.
    /// </summary>
    /// <param name="store">The progress of people.</param>
    /// <param name="enrollments">The enrollments.</param>
    /// <param name="contentManager">The content manager.</param>
    public LearningPathImporter(
        LearningPathProgressStore store,
        IEnrollmentStore enrollments,
        IContentManager contentManager)
    {
        _store = store;
        _enrollments = enrollments;
        _contentManager = contentManager;
    }

    /// <inheritdoc />
    public async Task<LearningPathProgress> ImportAsync(LearningPathProgress progress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentException.ThrowIfNullOrEmpty(progress.PathId);
        ArgumentException.ThrowIfNullOrEmpty(progress.UserId);

        // The path may still be a draft while its courses are brought.
        if (await _contentManager.GetAsync(progress.PathId, VersionOptions.Latest) is not { } item || !item.TryGet<LearningPathPart>(out var path))
        {
            return null;
        }

        var completed = (await _enrollments.ListByUserAsync(progress.UserId, cancellationToken))
            .Where(enrollment => enrollment.Status == EnrollmentStatus.Completed)
            .Select(enrollment => enrollment.CourseId)
            .ToHashSet(StringComparer.Ordinal);
        var existing = await _store.FindAsync(progress.PathId, progress.UserId, cancellationToken);
        var stored = existing ?? new LearningPathProgress { PathId = progress.PathId, UserId = progress.UserId };

        stored.State = progress.State;
        stored.Source = progress.Source;
        stored.SourceId = progress.SourceId;
        stored.StartedBy = progress.StartedBy;
        stored.StartedUtc = progress.StartedUtc;
        stored.DueUtc = progress.DueUtc;
        stored.CompletedUtc = progress.State == LearningPathState.Completed ? progress.CompletedUtc ?? progress.StartedUtc : null;
        stored.CompletedCourseIds = LearningPathRules.CourseIds(path).Where(completed.Contains).ToList();
        stored.OpenedStage = Math.Min(LearningPathRules.OpenStage(path, completed), Math.Max(0, LearningPathRules.Stages(path).Count - 1));

        if (existing is null)
        {
            await _store.CreateAsync(stored, cancellationToken);
        }
        else
        {
            await _store.UpdateAsync(stored, cancellationToken);
        }

        return stored;
    }
}
