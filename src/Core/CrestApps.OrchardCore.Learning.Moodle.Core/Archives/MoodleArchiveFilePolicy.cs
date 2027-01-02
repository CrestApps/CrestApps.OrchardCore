using CrestApps.OrchardCore.FileStorage;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Archives;

/// <summary>
/// Opens a file of the archive to the people who may read the item it belongs to.
/// </summary>
internal sealed class MoodleArchiveFilePolicy : IProtectedFileAccessPolicy<MoodleArchiveFiles>
{
    private readonly IMoodleArchiveStore _store;
    private readonly MoodleArchiveAccess _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleArchiveFilePolicy"/> class.
    /// </summary>
    /// <param name="store">The archive.</param>
    /// <param name="access">Says who may read it.</param>
    public MoodleArchiveFilePolicy(
        IMoodleArchiveStore store,
        MoodleArchiveAccess access)
    {
        _store = store;
        _access = access;
    }

    /// <inheritdoc/>
    public async Task<bool> CanReadAsync(ProtectedFileAccess access, CancellationToken cancellationToken = default)
        => access is { User: not null, ResourceId.Length: > 0, FileId.Length: > 0 } &&
            await _store.FindByIdAsync(access.ResourceId, cancellationToken) is { } item &&
            item.Posts.Any(post => post.Files.Any(file => file.FileId == access.FileId)) &&
            await _access.CanReadAsync(access.User, item.CourseId);
}
