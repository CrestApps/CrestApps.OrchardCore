using System.Globalization;
using CrestApps.OrchardCore.Attachments.Models;
using CrestApps.OrchardCore.FileStorage;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.FileStorage;
using OrchardCore.Infrastructure.Html;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

/// <summary>
/// Makes items of the archive: HTML without anything that runs, and the files in the protected area.
/// </summary>
internal sealed class MoodleArchiveBuilder
{
    // Enough to tell a picture by its content.
    private const int SignatureLength = 64;

    private readonly IProtectedFileStore<MoodleArchiveFiles> _files;
    private readonly IHtmlSanitizerService _sanitizer;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleArchiveBuilder"/> class.
    /// </summary>
    /// <param name="files">The protected area.</param>
    /// <param name="sanitizer">Takes out what runs.</param>
    public MoodleArchiveBuilder(
        IProtectedFileStore<MoodleArchiveFiles> files,
        IHtmlSanitizerService sanitizer)
    {
        _files = files;
        _sanitizer = sanitizer;
    }

    /// <summary>
    /// Gets a hash of what Moodle has, which changes when somebody changes it there.
    /// </summary>
    /// <param name="work">The item.</param>
    /// <returns>The hash.</returns>
    public static string GetHash(MoodleArchiveWork work)
        => MoodleHash.Of(
        [
            work.CourseId,
            work.ActivityTitle,
            work.Draft.Title,
            .. work.Draft.Posts.SelectMany(post => new[] { post.Id, post.ParentId, work.FindUser(post), post.Title, post.Text, post.Format, Format(post.WrittenUtc) }
                .Concat(post.Files.SelectMany(file => new[] { MoodleFiles.PathOf(MoodleArchiveFileRows.ToFile(file)), file.Get("contenthash") }))),
        ]);

    /// <summary>
    /// Gets the version of an item, which changes when the text of a person is removed here.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>The version.</returns>
    public static string GetVersion(MoodleArchiveItem item)
        => MoodleHash.Of(
        [
            item.Title,
            .. item.Posts.SelectMany(post => new[] { post.Id, post.UserId, post.Title, post.Html, $"{post.IsRemoved}", $"{post.Files.Count}" }),
        ]);

    /// <summary>
    /// Makes the HTML of a text.
    /// </summary>
    /// <param name="post">The text.</param>
    /// <returns>The HTML, or <see langword="null"/> when there is none.</returns>
    public string ToHtml(MoodleArchiveDraftPost post)
        => MoodleArchiveText.ToHtml(post.Text, post.Format) is { } html ? MoodleArchiveText.DropOwnLinks(_sanitizer.Sanitize(html)) : null;

    /// <summary>
    /// Writes what Moodle has to an item.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="work">What Moodle has.</param>
    /// <param name="source">The source of the files.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many files could not be kept.</returns>
    public async Task<int> FillAsync(MoodleArchiveItem item, MoodleArchiveWork work, IMoodleRecordSource source, CancellationToken cancellationToken)
    {
        var replaced = item.Posts.SelectMany(post => post.Files).ToList();
        var touched = replaced.Select(file => file.FileId).ToList();
        var left = 0;

        if (replaced.Count > 0 || work.Draft.Posts.Any(post => post.Files.Count > 0))
        {
            // Files aren't part of the transaction. Once it is over, those the stored item doesn't name go: the replaced
            // ones after a commit, the new ones when it failed.
            ShellScope.AddDeferredTask(scope => RemoveUnusedAsync(scope.ServiceProvider, item.ItemId, touched));
        }

        item.CourseId = work.CourseId;
        item.Kind = work.Draft.Kind;
        item.ActivityTitle = work.ActivityTitle;
        item.Title = work.Draft.Title;
        item.WrittenUtc = work.Draft.Posts.Select(post => post.WrittenUtc).FirstOrDefault(time => time is not null);

        var posts = new List<MoodleArchivePost>();

        foreach (var draft in work.Draft.Posts)
        {
            var post = new MoodleArchivePost
            {
                Id = draft.Id,
                ParentId = draft.ParentId,
                UserId = work.FindUser(draft),
                IsOfPerson = !string.IsNullOrEmpty(draft.PersonId) && draft.PersonId != "0",
                Title = draft.Title,
                Html = ToHtml(draft),
                WrittenUtc = draft.WrittenUtc,
            };

            foreach (var file in draft.Files.DistinctBy(file => (MoodleFiles.PathOf(MoodleArchiveFileRows.ToFile(file)), file.Get("contenthash"))))
            {
                if (await KeepAsync(file, replaced, source, cancellationToken) is { } kept)
                {
                    touched.Add(kept.FileId);
                    post.Files.Add(kept);
                }
                else
                {
                    left++;
                }
            }

            posts.Add(post);
        }

        item.Posts = posts;

        return left;
    }

    private async Task<MoodleArchiveFile> KeepAsync(MoodleRecord row, List<MoodleArchiveFile> replaced, IMoodleRecordSource source, CancellationToken cancellationToken)
    {
        var file = MoodleArchiveFileRows.ToFile(row);
        var path = MoodleFiles.PathOf(file);

        if (replaced.Find(other => other.Path == path && other.ContentHash == file.ContentHash) is { } same)
        {
            replaced.Remove(same);

            return same;
        }

        var start = new byte[SignatureLength];

        if (await source.OpenFileAsync(file.ContentHash, cancellationToken) is not { } first)
        {
            return null;
        }

        await using (first)
        {
            Array.Resize(ref start, await first.ReadAtLeastAsync(start, SignatureLength, throwOnEndOfStream: false, cancellationToken));
        }

        await using var content = await source.OpenFileAsync(file.ContentHash, cancellationToken);

        try
        {
            var stored = await _files.SaveAsync(file.FileName, content, cancellationToken);

            return new MoodleArchiveFile
            {
                FileId = stored.FileId,
                FileName = file.FileName,
                Path = path,
                Size = stored.Size,
                ImageType = FileFormats.Detect(start, file.FileName, declaredContentType: null, FileFormats.Images)?.ContentType,
                ContentHash = file.ContentHash,
            };
        }
        catch (FileStoreException)
        {
            // Refused, for instance by the virus scanner. The text is kept without it.
            return null;
        }
    }

    private static string Format(DateTime? time)
        => time?.ToString("s", CultureInfo.InvariantCulture);

    private static async Task RemoveUnusedAsync(IServiceProvider services, string itemId, List<string> fileIds)
    {
        var item = await services.GetRequiredService<IMoodleArchiveStore>().FindByIdAsync(itemId);
        var used = (item?.Posts ?? []).SelectMany(post => post.Files).Select(file => file.FileId).ToHashSet(StringComparer.Ordinal);
        var files = services.GetRequiredService<IProtectedFileStore<MoodleArchiveFiles>>();

        foreach (var fileId in fileIds.Where(fileId => !used.Contains(fileId)))
        {
            await files.DeleteAsync(fileId);
        }
    }
}
