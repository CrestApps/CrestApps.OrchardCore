using System.Net.Mail;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// The accounts of a source: who shares an email, and what each person filled in.
/// </summary>
internal sealed class MoodlePeople
{
    private readonly Dictionary<string, MoodlePerson> _people;
    private readonly Dictionary<string, List<MoodleProfileValue>> _values;

    private MoodlePeople(Dictionary<string, MoodlePerson> people, Dictionary<string, List<MoodleProfileValue>> values)
    {
        _people = people;
        _values = values;
        Shared = people.Values
            .Where(person => person.IsUsable)
            .GroupBy(person => person.EmailKey, StringComparer.Ordinal)
            .Where(group => group.Skip(1).Any())
            .ToDictionary(group => group.Key, group => (IReadOnlyList<MoodlePerson>)[.. group], StringComparer.Ordinal);
    }

    /// <summary>
    /// Gets everybody.
    /// </summary>
    public IReadOnlyCollection<MoodlePerson> All => _people.Values;

    /// <summary>
    /// Gets the accounts that have the same email, by that email.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<MoodlePerson>> Shared { get; }

    /// <summary>
    /// Gets the people of a source. They are read once.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The people.</returns>
    public static Task<MoodlePeople> GetAsync(IMoodleRecordSource source)
        => source.RememberAsync(nameof(MoodlePeople), ReadAsync);

    /// <summary>
    /// Gets the key of the question about an email several accounts have. It does not show the email.
    /// </summary>
    /// <param name="emailKey">The email.</param>
    /// <returns>The key.</returns>
    public static string GetSharedEmailQuestion(string emailKey)
        => "people:email:" + MoodleHash.Of(emailKey)[..16];

    /// <summary>
    /// Finds a person.
    /// </summary>
    /// <param name="id">The id in Moodle.</param>
    /// <returns>The person, or <see langword="null"/>.</returns>
    public MoodlePerson Find(string id)
        => id is not null && _people.TryGetValue(id, out var person) ? person : null;

    /// <summary>
    /// Gets what a person filled in.
    /// </summary>
    /// <param name="id">The id of the person in Moodle.</param>
    /// <returns>The values.</returns>
    public IReadOnlyList<MoodleProfileValue> GetValues(string id)
        => _values.TryGetValue(id, out var values) ? values : [];

    private static async Task<MoodlePeople> ReadAsync(IMoodleRecordSource source)
    {
        var people = new Dictionary<string, MoodlePerson>(StringComparer.Ordinal);
        var values = new Dictionary<string, List<MoodleProfileValue>>(StringComparer.Ordinal);

        await foreach (var record in source.ReadAsync(MoodleTables.Users))
        {
            people[record.Id] = new MoodlePerson(record, GetEmailKey(record.Get("email")));

            foreach (var column in MoodleProfileValue.Columns)
            {
                Add(record.Id, new MoodleProfileValue(column, null, record.Get(column)));
            }
        }

        await foreach (var record in source.ReadAsync(MoodleTables.UserInfoData))
        {
            Add(record.Get("userid"), new MoodleProfileValue(record.Get("shortname"), record.Get("datatype"), record.Get("data")));
        }

        return new MoodlePeople(people, values);

        void Add(string userId, MoodleProfileValue value)
        {
            if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(value.Name) || string.IsNullOrWhiteSpace(value.Value) || (value.DataType == "datetime" && value.Value == "0"))
            {
                return;
            }

            if (!values.TryGetValue(userId, out var list))
            {
                values[userId] = list = [];
            }

            list.Add(value);
        }
    }

    private static string GetEmailKey(string email)
        => MailAddress.TryCreate(email?.Trim(), out var address) && address.Address == email.Trim() && address.Host.Contains('.', StringComparison.Ordinal)
            ? address.Address.ToLowerInvariant()
            : null;
}
