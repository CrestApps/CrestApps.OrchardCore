using CrestApps.OrchardCore.FileStorage;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;
using CrestApps.OrchardCore.PersonalData;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Exports what a person wrote in the archive, and removes it on request. The posts of other people stay, so a topic can
/// still be followed. Of a page of a wiki, which many people write together, only the name is removed.
/// </summary>
internal sealed class MoodleArchivePersonalDataContributor : IPersonalDataContributor
{
    private const string Kind = "MoodleArchivePost";

    private readonly IMoodleArchiveStore _store;
    private readonly IProtectedFileStore<MoodleArchiveFiles> _files;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleArchivePersonalDataContributor"/> class.
    /// </summary>
    /// <param name="store">The archive.</param>
    /// <param name="files">The files of the archive.</param>
    public MoodleArchivePersonalDataContributor(
        IMoodleArchiveStore store,
        IProtectedFileStore<MoodleArchiveFiles> files)
    {
        _store = store;
        _files = files;
    }

    /// <inheritdoc />
    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var userId in context.Subject.UserIds)
        {
            foreach (var item in await _store.FindByAuthorAsync(userId, cancellationToken))
            {
                foreach (var post in item.Posts.Where(post => post.UserId == userId))
                {
                    var record = context.Add(Kind, $"{item.ItemId}:{post.Id}", post.Title ?? item.Title, post.WrittenUtc);

                    record.Fields["Activity"] = item.ActivityTitle;
                    record.Fields["Course"] = item.CourseId;
                    record.Fields["Text"] = MoodleQuestionMapper.Lines(post.Html);
                    record.Fields["Files"] = string.Join(", ", post.Files.Select(file => file.FileName));
                }
            }
        }
    }

    /// <inheritdoc />
    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var userId in context.Subject.UserIds)
        {
            foreach (var item in await _store.FindByAuthorAsync(userId, cancellationToken))
            {
                foreach (var post in item.Posts.Where(post => post.UserId == userId).ToList())
                {
                    await RemoveAsync(item, post, cancellationToken);
                    context.Result.Count(Kind);
                }

                await _store.UpdateAsync(item, cancellationToken);
            }
        }
    }

    private async Task RemoveAsync(MoodleArchiveItem item, MoodleArchivePost post, CancellationToken cancellationToken)
    {
        post.UserId = null;

        if (item.Kind == MoodleArchiveKinds.Wiki && post == item.Posts[0])
        {
            return;
        }

        foreach (var file in post.Files)
        {
            await _files.DeleteAsync(file.FileId, cancellationToken);
        }

        post.Files = [];
        post.Title = null;
        post.Html = null;
        post.IsRemoved = true;

        // The title of an item is what its first author wrote.
        if (post == item.Posts[0])
        {
            item.Title = null;
        }
    }
}
