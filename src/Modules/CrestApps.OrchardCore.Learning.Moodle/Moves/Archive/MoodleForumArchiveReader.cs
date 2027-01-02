using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

/// <summary>
/// Reads the topics of forums with their posts.
/// </summary>
internal sealed class MoodleForumArchiveReader : IMoodleArchiveReader
{
    private const string Topic = "discussion";

    /// <inheritdoc />
    public string Kind => MoodleTables.ForumDiscussions;

    /// <inheritdoc />
    public bool CanRead(IMoodleRecordSource source)
        => source.Tables.Contains(Kind) && source.Tables.Contains(MoodleTables.ForumPosts);

    /// <inheritdoc />
    public IAsyncEnumerable<MoodleRecord> ReadAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default)
        => source.ReadWithChildrenAsync(Kind, [(MoodleTables.ForumPosts, Topic)], cancellationToken);

    /// <inheritdoc />
    public MoodleArchiveDraft Build(MoodleRecord record, MoodleArchiveRows rows)
    {
        var title = record.Get("name");

        return new MoodleArchiveDraft(MoodleArchiveKinds.Forum, title,
        [
            .. record.ChildrenOf(MoodleTables.ForumPosts)
                .OrderBy(post => post.GetNumber("created"))
                .ThenBy(post => post.GetNumber("parent"))
                .Select(post => new MoodleArchiveDraftPost(post.Id, post.Get("message"), post.Get("messageformat"), post.GetTimeUtc("created"))
                {
                    PersonId = post.Get("userid"),
                    ParentId = post.GetNumber("parent") > 0 ? post.Get("parent") : null,
                    Title = IsOwnTitle(post.Get("subject"), title) ? post.Get("subject") : null,
                    Files = [.. rows.FindFiles("mod_forum/post", post.Id), .. rows.FindFiles("mod_forum/attachment", post.Id)],
                    Row = post,
                }),
        ]);
    }

    // Moodle fills the subject of a reply in with the one of the topic.
    private static bool IsOwnTitle(string subject, string title)
        => !string.IsNullOrWhiteSpace(subject) && !subject.EndsWith(title ?? string.Empty, StringComparison.Ordinal);
}
