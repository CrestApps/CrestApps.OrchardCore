using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// A source with the rows a test gives it.
/// </summary>
internal sealed class StubRecordSource : IMoodleRecordSource
{
    private Dictionary<string, List<MoodleRecord>> _tables = [];
    private Dictionary<string, byte[]> _files = [];

    public string SiteKey { get; init; } = "moodle:test";

    public string WwwRoot => "https://moodle.test";

    public string Release => "4.5";

    public bool HasPeople => true;

    public IReadOnlySet<string> Tables => _tables.Keys.ToHashSet(StringComparer.Ordinal);

    public IReadOnlyList<MoodleSourceCourse> Courses { get; init; } = [];

    /// <summary>
    /// Opens the same rows again, as every turn of a run does.
    /// </summary>
    public StubRecordSource Reopen()
        => new() { SiteKey = SiteKey, Courses = Courses, _tables = _tables, _files = _files };

    public StubRecordSource Add(string table, string id, params (string Column, string Value)[] values)
    {
        if (!_tables.TryGetValue(table, out var rows))
        {
            _tables[table] = rows = [];
        }

        rows.RemoveAll(row => row.Id == id);
        rows.Add(new MoodleRecord(table, id, values.ToDictionary(pair => pair.Column, pair => pair.Value, StringComparer.Ordinal)));

        return this;
    }

    /// <summary>
    /// Adds a person the way a course backup gives one.
    /// </summary>
    public StubRecordSource AddPerson(string id, string userName, string email, params (string Column, string Value)[] values)
        => Add(MoodleTables.Users, id,
        [
            .. new Dictionary<string, string>
            {
                ["username"] = userName,
                ["email"] = email,
                ["firstname"] = userName,
                ["lastname"] = "Person",
                ["confirmed"] = "1",
                ["lang"] = "en",
                ["timezone"] = "99",
                ["deleted"] = "0",
                ["contextid"] = "c" + id,
            }
            .Where(pair => values.All(value => value.Column != pair.Key))
            .Select(pair => (pair.Key, pair.Value)),
            .. values,
        ]);

    /// <summary>
    /// Gives a person a role on a level of Moodle.
    /// </summary>
    public StubRecordSource Assign(string id, string roleId, string userId, string level, string instanceId)
        => Add(MoodleTables.RoleAssignments, id, ("roleid", roleId), ("userid", userId), ("contextlevel", level), ("instanceid", instanceId));

    public string AddFile(byte[] content)
    {
        // Moodle names its files by this hash.
#pragma warning disable CA5350 // Do Not Use Weak Cryptographic Algorithms
        var hash = Convert.ToHexStringLower(SHA1.HashData(content));
#pragma warning restore CA5350 // Do Not Use Weak Cryptographic Algorithms

        _files[hash] = content;

        return hash;
    }

    public async IAsyncEnumerable<MoodleRecord> ReadAsync(string table, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;

        foreach (var row in _tables.GetValueOrDefault(table) ?? [])
        {
            yield return row;
        }
    }

    public Task<long> CountAsync(string table, CancellationToken cancellationToken = default)
        => Task.FromResult((long)(_tables.GetValueOrDefault(table)?.Count ?? 0));

    public Task<MoodleBackupReadResult> ReadCourseAsync(string courseId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task<Stream> OpenFileAsync(string contentHash, CancellationToken cancellationToken = default)
        => Task.FromResult<Stream>(_files.TryGetValue(contentHash, out var content) ? new MemoryStream(content) : null);

    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;
}
