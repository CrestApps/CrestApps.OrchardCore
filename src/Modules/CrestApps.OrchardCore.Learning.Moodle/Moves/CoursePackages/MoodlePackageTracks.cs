using System.Collections.Frozen;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.CoursePackages;

/// <summary>
/// Reads what packages wrote down for themselves. Moodle has a row for each value; here each person and package is one
/// record, and each attempt on a part of the package is one of its children.
/// </summary>
internal static partial class MoodlePackageTracks
{
    /// <summary>
    /// The value of a child with the number of the attempt.
    /// </summary>
    public const string Attempt = "attempt";

    /// <summary>
    /// The value of a child with the id of the part of the package.
    /// </summary>
    public const string Sco = "scoid";

    /// <summary>
    /// The value of a child with the time the package wrote last.
    /// </summary>
    public const string Time = "timemodified";

    private const string Module = "coursemoduleid";
    private const string User = "userid";

    // What is kept of an attempt that is not the last one.
    private static readonly FrozenSet<string> _summary = new[]
    {
        "x.start.time",
        "cmi.core.lesson_status",
        "cmi.core.score.raw",
        "cmi.core.score.min",
        "cmi.core.score.max",
        "cmi.completion_status",
        "cmi.success_status",
        "cmi.score.raw",
        "cmi.score.min",
        "cmi.score.max",
        "cmi.score.scaled",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Reads the history of each person with each package.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records.</returns>
    public static async IAsyncEnumerable<MoodleRecord> ReadAsync(IMoodleRecordSource source, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var done = new HashSet<string>(StringComparer.Ordinal);
        var people = new Dictionary<string, Person>(StringComparer.Ordinal);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        string moduleId = null;

        await foreach (var track in source.ReadAsync(MoodleTables.PackageTracks, cancellationToken))
        {
            var next = track.Get(Module) ?? string.Empty;

            if (next != moduleId)
            {
                foreach (var person in people)
                {
                    yield return person.Value.ToRecord(moduleId, person.Key);
                }

                people.Clear();
                moduleId = next;

                if (!done.Add(next))
                {
                    throw new InvalidDataException($"The rows of the table '{MoodleTables.PackageTracks}' for the activity '{next}' are not written one after the other.");
                }
            }

            var userId = track.Get(User) ?? string.Empty;

            if (!people.TryGetValue(userId, out var history))
            {
                people[userId] = history = new Person(track.Get("scormid"));
            }

            var element = track.Get("element") ?? string.Empty;

            if (!names.TryGetValue(element, out var name))
            {
                names[element] = name = GetName(element);
            }

            history.Add(track, name);
        }

        foreach (var person in people)
        {
            yield return person.Value.ToRecord(moduleId, person.Key);
        }
    }

    /// <summary>
    /// Gets the packages of a source.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>For each course module of a package, its row with its parts as children.</returns>
    public static Task<Dictionary<string, MoodleRecord>> GetPackagesAsync(IMoodleRecordSource source)
        => source.RememberAsync("packages", async source =>
        {
            var parts = new List<MoodleRecord>();
            var packages = new Dictionary<string, MoodleRecord>(StringComparer.Ordinal);

            await foreach (var part in source.ReadAsync(MoodleTables.PackageScos))
            {
                parts.Add(part);
            }

            var byPackage = parts.ToLookup(part => part.Get("scorm"), StringComparer.Ordinal);

            await foreach (var package in source.ReadAsync(MoodleTables.Packages))
            {
                packages.TryAdd(package.Get(Module) ?? string.Empty, package.With([.. byPackage[package.Id]]));
            }

            return packages;
        });

    // Moodle writes the values of SCORM 1.2 lists as "cmi.interactions_0.id", and those of SCORM 2004 as
    // "cmi.interactions.0.id". The standards have only the second form.
    private static string GetName(string element)
        => IndexPattern().Replace(element, ".$1");

    private sealed class Person
    {
        private readonly string _packageId;
        private readonly Dictionary<(long Attempt, string Sco), Dictionary<string, string>> _values = [];
        private long _last;

        public Person(string packageId)
        {
            _packageId = packageId;
        }

        // A course can have thousands of people who did a hundred things in a package, so the details of an attempt go as
        // soon as there is a later one.
        public void Add(MoodleRecord track, string name)
        {
            var attempt = Math.Max(track.GetNumber(Attempt), 1);

            if (attempt > _last)
            {
                _last = attempt;

                foreach (var earlier in _values.Values)
                {
                    foreach (var detail in earlier.Keys.Where(key => key != Time && !_summary.Contains(key)).ToList())
                    {
                        earlier.Remove(detail);
                    }
                }
            }

            var key = (attempt, track.Get(Sco) ?? string.Empty);

            if (!_values.TryGetValue(key, out var values))
            {
                _values[key] = values = new Dictionary<string, string>(StringComparer.Ordinal);
            }

            values[Time] = Math.Max(track.GetNumber(Time), long.Parse(values.GetValueOrDefault(Time, "0"), CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture);

            if (attempt == _last || _summary.Contains(name))
            {
                values[name] = track.Get("value");
            }
        }

        public MoodleRecord ToRecord(string moduleId, string userId)
        {
            var id = $"{_packageId}-{userId}";

            return new MoodleRecord(MoodleLedgerKinds.PackageHistory, id, new Dictionary<string, string>(StringComparer.Ordinal) { [Module] = moduleId, [User] = userId })
                .With(
                [
                    .. _values.OrderBy(attempt => attempt.Key.Attempt).ThenBy(attempt => attempt.Key.Sco, StringComparer.Ordinal).Select(attempt =>
                    {
                        attempt.Value[Attempt] = attempt.Key.Attempt.ToString(CultureInfo.InvariantCulture);
                        attempt.Value[Sco] = attempt.Key.Sco;

                        return new MoodleRecord(MoodleTables.PackageTracks, $"{id}-{attempt.Value[Attempt]}-{attempt.Key.Sco}", attempt.Value);
                    }),
                ]);
        }
    }

    [GeneratedRegex(@"_(\d+)(?=\.|$)")]
    private static partial Regex IndexPattern();
}
