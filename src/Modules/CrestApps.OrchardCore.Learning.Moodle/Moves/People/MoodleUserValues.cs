using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// What a user here gets from an account in Moodle.
/// </summary>
internal sealed record MoodleUserValues
{
    /// <summary>
    /// Gets the email.
    /// </summary>
    public string Email { get; init; }

    /// <summary>
    /// Gets whether the person proved to have the email.
    /// </summary>
    public bool IsEmailConfirmed { get; init; }

    /// <summary>
    /// Gets whether the person may sign in.
    /// </summary>
    public bool IsEnabled { get; init; }

    /// <summary>
    /// Gets the first name.
    /// </summary>
    public string FirstName { get; init; }

    /// <summary>
    /// Gets the middle name.
    /// </summary>
    public string MiddleName { get; init; }

    /// <summary>
    /// Gets the last name.
    /// </summary>
    public string LastName { get; init; }

    /// <summary>
    /// Gets the language, when the site has it.
    /// </summary>
    public string Culture { get; init; }

    /// <summary>
    /// Gets the time zone, when the person chose one.
    /// </summary>
    public string TimeZoneId { get; init; }

    /// <summary>
    /// Gets the hash of the file with the picture.
    /// </summary>
    public string Picture { get; init; }

    /// <summary>
    /// Gets the values of the mapped profile fields, by field.
    /// </summary>
    public IReadOnlyDictionary<MoodleProfileTarget, JsonObject> Fields { get; init; } = new Dictionary<MoodleProfileTarget, JsonObject>();

    /// <summary>
    /// Hashes the values.
    /// </summary>
    /// <returns>The hash.</returns>
    public string GetHash()
        => MoodleHash.Of(
        [
            Email, IsEmailConfirmed ? "1" : "0", IsEnabled ? "1" : "0", FirstName, MiddleName, LastName, Culture, TimeZoneId, Picture,
            .. Fields.OrderBy(pair => pair.Key.Value, StringComparer.Ordinal).SelectMany(pair => new[] { pair.Key.Value, pair.Value.ToJsonString() }),
        ]);
}
