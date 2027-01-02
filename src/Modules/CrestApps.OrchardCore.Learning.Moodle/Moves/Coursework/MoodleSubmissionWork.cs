using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;

/// <summary>
/// Puts the rows of an assignment together: each attempt of a person is one record with its text, its grade, the comment
/// and the files. The work of a team becomes the work of each member.
/// </summary>
internal static class MoodleSubmissionWork
{
    /// <summary>
    /// The value that says it is the last attempt of the person.
    /// </summary>
    public const string IsLast = "islast";

    /// <summary>
    /// The value that says the grader wants the work once more.
    /// </summary>
    public const string IsReopened = "isreopened";

    /// <summary>
    /// The value of a grade with the id of the work it belongs to.
    /// </summary>
    public const string WorkId = "workid";

    /// <summary>
    /// The value of a grade with the kind of the work it belongs to.
    /// </summary>
    public const string WorkKind = "workkind";

    private const string Module = "coursemoduleid";
    private const string Course = "courseid";
    private const string User = "userid";
    private const string Attempt = "attemptnumber";
    private const string Group = "groupid";
    private const string Status = "status";
    private const string Submitted = "submitted";
    private const string Reopened = "reopened";

    private static readonly IReadOnlyList<(string, string)> _ofSubmissions =
    [
        (MoodleTables.SubmissionTexts, Module),
        (MoodleTables.SubmissionGrades, Module),
        (MoodleTables.SubmissionFeedback, Module),
        (MoodleTables.SubmissionFlags, Module),
    ];

    private static readonly IReadOnlyList<(string, string)> _ofGrades =
    [
        (MoodleTables.Submissions, Module),
        (MoodleTables.SubmissionTexts, Module),
        (MoodleTables.SubmissionFeedback, Module),
        (MoodleTables.SubmissionFlags, Module),
    ];

    /// <summary>
    /// Reads the submissions. Those of an assignment for teams come as they are, as <see cref="ReadTeamsAsync"/> gives
    /// the work of each member.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records.</returns>
    public static async IAsyncEnumerable<MoodleRecord> ReadAsync(IMoodleRecordSource source, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var rows = await MoodleAssignmentRows.GetAsync(source);
        var files = await MoodleSubmissionFiles.GetAsync(source);

        await foreach (var group in source.ReadGroupsAsync(MoodleTables.Submissions, record => record.Get(Module), _ofSubmissions, cancellationToken))
        {
            foreach (var record in rows.IsOfTeams(group.Key) ? group.Records : Combine(new Parts(group.Records, group.Children, files)))
            {
                yield return record;
            }
        }
    }

    /// <summary>
    /// Reads the work of teams, once for each member.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records.</returns>
    public static async IAsyncEnumerable<MoodleRecord> ReadTeamsAsync(IMoodleRecordSource source, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var rows = await MoodleAssignmentRows.GetAsync(source);
        var files = await MoodleSubmissionFiles.GetAsync(source);

        await foreach (var group in source.ReadGroupsAsync(MoodleTables.Submissions, record => record.Get(Module), _ofSubmissions, cancellationToken))
        {
            if (!rows.IsOfTeams(group.Key))
            {
                continue;
            }

            foreach (var record in Share(new Parts(group.Records, group.Children, files), rows.Groups))
            {
                yield return record;
            }
        }
    }

    /// <summary>
    /// Reads the grades. One of work that was handed in only says so. One without any, such as for something the grader
    /// saw a person do, comes with its comment and files.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records.</returns>
    public static async IAsyncEnumerable<MoodleRecord> ReadGradesAsync(IMoodleRecordSource source, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var rows = await MoodleAssignmentRows.GetAsync(source);
        var files = await MoodleSubmissionFiles.GetAsync(source);

        await foreach (var group in source.ReadGroupsAsync(MoodleTables.SubmissionGrades, record => record.Get(Module), _ofGrades, cancellationToken))
        {
            var submissions = group.Children.Where(child => child.Table == MoodleTables.Submissions).ToList();
            var parts = new Parts(submissions, [.. group.Children.Except(submissions), .. group.Records], files);
            var isOfTeams = rows.IsOfTeams(group.Key);
            var works = (isOfTeams ? Share(parts, rows.Groups) : Combine(parts)).ToDictionary(work => (work.Get(User), work.GetNumber(Attempt)));
            var alone = group.Records.Where(grade => !works.ContainsKey((grade.Get(User), grade.GetNumber(Attempt)))).ToLookup(grade => grade.Get(User), StringComparer.Ordinal);

            foreach (var grade in group.Records)
            {
                if (works.TryGetValue((grade.Get(User), grade.GetNumber(Attempt)), out var work))
                {
                    yield return Change(grade, (WorkId, work.Id), (WorkKind, isOfTeams ? MoodleLedgerKinds.TeamWork : MoodleTables.Submissions));

                    continue;
                }

                var isLast = alone[grade.Get(User)].All(other => other.GetNumber(Attempt) <= grade.GetNumber(Attempt));

                yield return Change(grade, (IsLast, isLast ? "1" : "0")).With([.. parts.Of(grade, null, grade.Get(User))]);
            }
        }
    }

    /// <summary>
    /// Gets whether there is something to keep of an attempt: it was handed in, or graded.
    /// </summary>
    /// <param name="work">The attempt.</param>
    /// <returns><see langword="true"/> if there is.</returns>
    public static bool IsKept(MoodleRecord work)
        => work.Get(Status) == Submitted || GetPoints(work) is not null || HasFeedback(work);

    /// <summary>
    /// Gets whether an attempt has anything of the learner.
    /// </summary>
    /// <param name="work">The attempt.</param>
    /// <returns><see langword="true"/> if it has a text or a file.</returns>
    public static bool HasContent(MoodleRecord work)
        => work.ChildrenOf(MoodleTables.SubmissionTexts).Any(text => !string.IsNullOrWhiteSpace(text.Get("onlinetext")))
            || work.ChildrenOf(MoodleTables.Files).Any(IsWork);

    /// <summary>
    /// Gets whether the grader wrote or attached anything.
    /// </summary>
    /// <param name="work">The attempt.</param>
    /// <returns><see langword="true"/> if there is a comment or a file.</returns>
    public static bool HasFeedback(MoodleRecord work)
        => work.ChildrenOf(MoodleTables.SubmissionFeedback).Any(comment => !string.IsNullOrWhiteSpace(comment.Get("commenttext")))
            || work.ChildrenOf(MoodleTables.Files).Any(file => !IsWork(file));

    /// <summary>
    /// Gets the points a grader gave. Moodle writes -1 when they only looked at it.
    /// </summary>
    /// <param name="work">The attempt, or the grade itself.</param>
    /// <returns>The points, or <see langword="null"/>.</returns>
    public static decimal? GetPoints(MoodleRecord work)
        => GetGrade(work)?.GetDecimal("grade") is >= 0 and var points ? points : null;

    /// <summary>
    /// Gets the grade of an attempt.
    /// </summary>
    /// <param name="work">The attempt, or the grade itself.</param>
    /// <returns>The row of the grade, or <see langword="null"/>.</returns>
    public static MoodleRecord GetGrade(MoodleRecord work)
        => work.Table == MoodleTables.SubmissionGrades ? work : work.ChildrenOf(MoodleTables.SubmissionGrades).FirstOrDefault();

    /// <summary>
    /// Gets whether a file is of the learner, and not of the grader.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns><see langword="true"/> if the learner handed it in.</returns>
    public static bool IsWork(MoodleRecord file)
        => file.Get("component")?.StartsWith("assignsubmission_", StringComparison.Ordinal) == true;

    private static IEnumerable<MoodleRecord> Combine(Parts parts)
        => Mark(parts.Submissions.Select(submission => submission.With([.. parts.Of(parts.FindGrade(submission.Get(User), submission.GetNumber(Attempt)), submission, submission.Get(User))])));

    // A team hands in once. Each member also has a row, which says only that they agreed, and may have a grade of their own.
    private static IEnumerable<MoodleRecord> Share(Parts parts, ILookup<string, string> groups)
    {
        var teams = parts.Submissions.Where(IsTeam).ToList();
        var own = parts.Submissions.Where(submission => !IsTeam(submission)).ToLookup(submission => submission.Get(User), StringComparer.Ordinal);
        var grouped = teams.SelectMany(team => groups[team.Get(Group) ?? string.Empty]).ToHashSet(StringComparer.Ordinal);
        var shared = new List<MoodleRecord>();
        var taken = new HashSet<(string, long)>();

        foreach (var team in teams)
        {
            // Who is in no group is in the team that has none.
            var members = team.GetNumber(Group) == 0
                ? own.Select(person => person.Key).Where(person => !grouped.Contains(person))
                : groups[team.Get(Group)];

            foreach (var member in members.Where(member => member is not null && taken.Add((member, team.GetNumber(Attempt)))))
            {
                shared.Add(new MoodleRecord(MoodleLedgerKinds.TeamWork, $"{team.Id}-{member}", Change(team, (User, member)).Values)
                    .With([.. parts.Of(parts.FindGrade(member, team.GetNumber(Attempt)), team, member)]));
            }
        }

        return Mark(shared);
    }

    private static bool IsTeam(MoodleRecord submission)
        => submission.GetNumber(User) == 0;

    private static IEnumerable<MoodleRecord> Mark(IEnumerable<MoodleRecord> works)
    {
        foreach (var person in works.GroupBy(work => work.Get(User), StringComparer.Ordinal))
        {
            var attempts = person.OrderBy(work => work.GetNumber(Attempt)).ToList();
            var last = attempts.FindLastIndex(IsKept);
            var isReopened = last >= 0 && attempts.Skip(last + 1).Any(work => work.Get(Status) == Reopened);

            foreach (var (index, attempt) in attempts.Index())
            {
                yield return Change(attempt, (IsLast, index == last ? "1" : "0"), (IsReopened, index == last && isReopened ? "1" : "0")).With(attempt.Children);
            }
        }
    }

    private static MoodleRecord Change(MoodleRecord record, params (string Name, string Value)[] changes)
    {
        var values = new Dictionary<string, string>(record.Values, StringComparer.Ordinal);

        foreach (var (name, value) in changes)
        {
            values[name] = value;
        }

        return new MoodleRecord(record.Table, record.Id, values);
    }

    private sealed class Parts
    {
        private readonly MoodleSubmissionFiles _files;
        private readonly Dictionary<string, MoodleRecord> _texts;
        private readonly Dictionary<string, MoodleRecord> _comments;
        private readonly Dictionary<string, MoodleRecord> _flags;
        private readonly Dictionary<(string, long), MoodleRecord> _grades = [];

        public Parts(IReadOnlyList<MoodleRecord> submissions, IReadOnlyList<MoodleRecord> others, MoodleSubmissionFiles files)
        {
            Submissions = submissions;
            _files = files;
            _texts = Index(MoodleTables.SubmissionTexts, "submission");
            _comments = Index(MoodleTables.SubmissionFeedback, "grade");
            _flags = Index(MoodleTables.SubmissionFlags, User);

            foreach (var grade in others.Where(other => other.Table == MoodleTables.SubmissionGrades))
            {
                _grades[(grade.Get(User), grade.GetNumber(Attempt))] = grade;
            }

            Dictionary<string, MoodleRecord> Index(string table, string column)
            {
                var found = new Dictionary<string, MoodleRecord>(StringComparer.Ordinal);

                foreach (var row in others.Where(other => other.Table == table))
                {
                    found[row.Get(column) ?? string.Empty] = row;
                }

                return found;
            }
        }

        public IReadOnlyList<MoodleRecord> Submissions { get; }

        public MoodleRecord FindGrade(string userId, long attempt)
            => _grades.GetValueOrDefault((userId, attempt));

        public IEnumerable<MoodleRecord> Of(MoodleRecord grade, MoodleRecord submission, string userId)
        {
            IEnumerable<MoodleRecord> rows =
            [
                submission is null ? null : _texts.GetValueOrDefault(submission.Id),
                grade,
                grade is null ? null : _comments.GetValueOrDefault(grade.Id),
                _flags.GetValueOrDefault(userId ?? string.Empty),
                .. submission is null ? [] : _files.FindWork(submission.Id),
                .. grade is null ? [] : _files.FindFeedback(grade.Id),
            ];

            return rows.Where(row => row is not null);
        }
    }
}
