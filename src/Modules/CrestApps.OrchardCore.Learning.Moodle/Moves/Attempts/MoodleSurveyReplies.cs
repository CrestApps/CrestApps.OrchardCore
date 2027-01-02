using System.Globalization;
using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;

/// <summary>
/// Reads the answers to feedbacks and choices, each reply as one record that has all its answers. Anonymous replies lose
/// who gave them, their id and their own time right here, so nothing that reads them further on can know.
/// </summary>
internal static class MoodleSurveyReplies
{
    /// <summary>
    /// What the name of a value with an answer begins with. The id of the question follows, or nothing for the question
    /// of a choice.
    /// </summary>
    public const string Answer = "answer:";

    /// <summary>
    /// The rows a reply was made of, next to the first.
    /// </summary>
    public const string OtherRows = "otherrows";

    /// <summary>
    /// The place of an anonymous reply among those of the activity. The first has all replies as its children.
    /// </summary>
    public const string Place = "anonymousplace";

    /// <summary>
    /// How many anonymous replies the activity has.
    /// </summary>
    public const string Count = "anonymouscount";

    /// <summary>
    /// A hash of all anonymous replies of the activity.
    /// </summary>
    public const string Hash = "anonymoushash";

    private const string Module = "coursemoduleid";
    private const string Course = "courseid";
    private const string User = "userid";
    private const string Time = "timemodified";

    /// <summary>
    /// Reads the replies to all activities of a kind.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="kind">The table of the replies.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The replies.</returns>
    public static async IAsyncEnumerable<MoodleRecord> ReadAsync(IMoodleRecordSource source, string kind, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var anonymous = await GetAnonymousAsync(source, kind);
        (string, string)[] children = kind == MoodleTables.FeedbackCompletions ? [(MoodleTables.FeedbackValues, Module)] : [];

        await foreach (var group in source.ReadGroupsAsync(kind, record => record.Get(Module), children, cancellationToken))
        {
            var isAnonymous = anonymous.Contains(group.Key);
            var replies = kind == MoodleTables.FeedbackCompletions ? ReadFeedback(group) : ReadChoice(group);
            var hidden = replies.Where(reply => isAnonymous || reply.Get("anonymous_response") == "1").ToList();

            foreach (var reply in replies.Except(hidden))
            {
                yield return reply;
            }

            foreach (var reply in Hide(kind, group, hidden))
            {
                yield return reply;
            }
        }
    }

    /// <summary>
    /// Gets whether a record stands for one of several anonymous replies.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <returns><see langword="true"/> if it does.</returns>
    public static bool IsAnonymous(MoodleRecord record)
        => record.Get(Place) is not null;

    /// <summary>
    /// Gets the id of the anonymous reply that has all replies of its activity.
    /// </summary>
    /// <param name="record">An anonymous reply.</param>
    /// <returns>The id.</returns>
    public static string GetFirstId(MoodleRecord record)
        => GetId(record.Get(Module), 1);

    private static string GetId(string moduleId, int place)
        => $"anonymous:{moduleId}:{place.ToString(CultureInfo.InvariantCulture)}";

    // The ledger has an entry for each reply, so the totals are right. None of them says which reply it is: the entries
    // only count, and name the survey.
    private static IEnumerable<MoodleRecord> Hide(string kind, MoodleRecordGroup group, List<MoodleRecord> replies)
    {
        if (replies.Count == 0)
        {
            yield break;
        }

        // All have the time of the last one. A day on which only one person did something would name them.
        var time = replies.Max(reply => reply.GetNumber(Time)).ToString(CultureInfo.InvariantCulture);
        var answers = replies
            .Select(reply => reply.Values.Where(value => value.Key.StartsWith(Answer, StringComparison.Ordinal)).ToDictionary(StringComparer.Ordinal))
            .Select(values => (Values: values, Hash: MoodleHash.Of(values.OrderBy(value => value.Key, StringComparer.Ordinal).SelectMany(value => new[] { value.Key, value.Value }))))
            .OrderBy(reply => reply.Hash, StringComparer.Ordinal)
            .ToList();
        var hash = MoodleHash.Of(answers.Select(reply => reply.Hash).Append(time));
        var all = answers
            .Select((reply, index) =>
            {
                reply.Values[Time] = time;

                return new MoodleRecord(kind, GetId(group.Key, index + 1), reply.Values);
            })
            .ToList();

        foreach (var (index, reply) in all.Index())
        {
            var place = new MoodleRecord(kind, reply.Id, new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [Module] = group.Key,
                [Course] = group.Records[0].Get(Course),
                [Place] = (index + 1).ToString(CultureInfo.InvariantCulture),
                [Count] = all.Count.ToString(CultureInfo.InvariantCulture),
                [Hash] = hash,
            });

            yield return index == 0 ? place.With(all) : place;
        }
    }

    private static List<MoodleRecord> ReadFeedback(MoodleRecordGroup group)
    {
        var values = group.Children.ToLookup(value => value.Get("completed"), StringComparer.Ordinal);

        return [.. group.Records.Select(reply => ToReply(reply, values[reply.Id].Select(value => (value.Get("item"), value.Get("value")))))];
    }

    // A choice that takes several options has a row for each of them.
    private static List<MoodleRecord> ReadChoice(MoodleRecordGroup group)
        =>
        [
            .. group.Records
                .GroupBy(answer => answer.Get(User), StringComparer.Ordinal)
                .Select(answers => ToReply(answers.MaxBy(answer => answer.GetNumber(Time)), [(string.Empty, string.Join('|', answers.Select(answer => answer.Get("optionid"))))], answers)),
        ];

    private static MoodleRecord ToReply(MoodleRecord row, IEnumerable<(string Question, string Value)> answers, IEnumerable<MoodleRecord> rows = null)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Module] = row.Get(Module),
            [Course] = row.Get(Course),
            [User] = row.Get(User),
            [Time] = row.Get(Time),
            ["anonymous_response"] = row.Get("anonymous_response"),
        };

        foreach (var (question, value) in answers)
        {
            values[Answer + question] = value;
        }

        if (rows?.Where(other => other.Id != row.Id).Select(other => other.Id).ToList() is { Count: > 0 } others)
        {
            values[OtherRows] = string.Join(',', others);
        }

        return new MoodleRecord(row.Table, row.Id, values);
    }

    private static Task<HashSet<string>> GetAnonymousAsync(IMoodleRecordSource source, string kind)
        => source.RememberAsync("anonymous:" + kind, async source =>
        {
            var anonymous = new HashSet<string>(StringComparer.Ordinal);

            // Teachers read who chose what in every choice, so only feedback is ever anonymous.
            if (kind != MoodleTables.FeedbackCompletions)
            {
                return anonymous;
            }

            await foreach (var activity in source.ReadAsync(MoodleTables.Feedbacks))
            {
                if (activity.Get("anonymous") == "1")
                {
                    anonymous.Add(activity.Get(Module) ?? string.Empty);
                }
            }

            return anonymous;
        });
}
