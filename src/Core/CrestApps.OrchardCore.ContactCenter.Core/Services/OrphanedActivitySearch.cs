namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// What one look for orphaned activities found.
/// </summary>
/// <param name="Activities">The orphaned activities.</param>
/// <param name="ReadAll"><see langword="true"/> when every candidate was examined; <see langword="false"/> when there were more
/// than the look could examine, so there may be more orphans than are listed.</param>
public sealed record OrphanedActivitySearch(IReadOnlyList<OrphanedActivity> Activities, bool ReadAll);
