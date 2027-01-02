using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core.Models;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Localization;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// Works out what a user here gets from an account in Moodle, and writes it.
/// </summary>
internal sealed class MoodleUserWriter
{
    private const string CultureSection = "UserLocalizationSettings";
    private const string TimeZoneSection = "UserTimeZone";

    private readonly ILocalizationService _localization;
    private readonly MoodleProfileTargets _targets;
    private readonly CustomUserSettingsService _customSettings;
    private readonly IUserAvatarWriter _avatars;

    private string[] _cultures;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleUserWriter"/> class.
    /// </summary>
    /// <param name="localization">The languages of the site.</param>
    /// <param name="targets">The fields of the users here.</param>
    /// <param name="customSettings">The custom user settings.</param>
    /// <param name="avatars">Sets pictures, when the site has them.</param>
    public MoodleUserWriter(
        ILocalizationService localization,
        MoodleProfileTargets targets,
        CustomUserSettingsService customSettings,
        IUserAvatarWriter avatars = null)
    {
        _localization = localization;
        _targets = targets;
        _customSettings = customSettings;
        _avatars = avatars;
    }

    /// <summary>
    /// Works out what the user gets.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="people">The people of the source.</param>
    /// <param name="person">The account in Moodle.</param>
    /// <returns>The values.</returns>
    public async Task<MoodleUserValues> GetValuesAsync(MoodleCarryContext context, MoodlePeople people, MoodlePerson person)
    {
        var record = person.Record;
        var fields = new Dictionary<MoodleProfileTarget, JsonObject>();
        var targets = await _targets.ListAsync();

        foreach (var value in people.GetValues(person.Id))
        {
            var answer = context.Answers.Get(value.Question);
            var target = targets.FirstOrDefault(target => target.Value == answer);

            // Two fields of Moodle may fill one field here, such as the two phone numbers: the first that has a value does.
            if (target is not null && !fields.ContainsKey(target) && MoodleProfileTargets.Convert(target, value) is { } content)
            {
                fields[target] = content;
            }
        }

        return new MoodleUserValues
        {
            Email = record.Get("email").Trim(),
            IsEmailConfirmed = record.GetFlag("confirmed"),
            IsEnabled = !record.GetFlag("suspended"),
            FirstName = Text(record.Get("firstname")),
            MiddleName = Text(record.Get("middlename")),
            LastName = Text(record.Get("lastname")),
            Culture = await GetCultureAsync(record.Get("lang")),
            TimeZoneId = GetTimeZone(record.Get("timezone")),
            Picture = _avatars is null ? null : (await MoodlePictures.GetAsync(context.Source)).Find(record),
            Fields = fields,
        };
    }

    /// <summary>
    /// Writes the values on a user. The caller saves it.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="values">The values.</param>
    /// <param name="context">The run.</param>
    /// <param name="person">The account in Moodle.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task ApplyAsync(User user, MoodleUserValues values, MoodleCarryContext context, MoodlePerson person, CancellationToken cancellationToken)
    {
        user.Email = values.Email;
        user.EmailConfirmed = values.IsEmailConfirmed;
        user.IsEnabled = values.IsEnabled;

        var name = user.GetOrCreate<UserFullNamePart>();

        name.FirstName = values.FirstName;
        name.MiddleName = values.MiddleName;
        name.LastName = values.LastName;
        user.Put(name);

        SetSection(user, CultureSection, "Culture", values.Culture);
        SetSection(user, TimeZoneSection, "TimeZoneId", values.TimeZoneId);

        foreach (var (target, content) in values.Fields)
        {
            await SetFieldAsync(user, target, content);
        }

        if (values.Picture is not null)
        {
            // The picture goes to the media library under the id of the user, so writing it again replaces it.
            await using var picture = await context.Source.OpenFileAsync(values.Picture, cancellationToken);

            if (picture is not null)
            {
                await _avatars.SetAvatarAsync(user, picture, cancellationToken);
            }
        }

        user.Put(new MoodleAccountMark
        {
            Source = context.Run.SourceSystem,
            Id = person.Id,
            Fields = [.. values.Fields.Keys.Select(target => target.Value).Order(StringComparer.Ordinal)],
        });
    }

    /// <summary>
    /// Hashes what a user has now of what a move wrote, to see whether somebody changed it here.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The hash.</returns>
    public static string GetVersion(User user)
    {
        var name = user.TryGet<UserFullNamePart>(out var part) ? part : new UserFullNamePart();

        return MoodleHash.Of(
        [
            user.Email, user.IsEnabled ? "1" : "0", name.FirstName, name.MiddleName, name.LastName,
            GetSection(user, CultureSection, "Culture"), GetSection(user, TimeZoneSection, "TimeZoneId"),
            .. MoodleAccountMark.Find(user)?.Fields.Select(field => GetField(user, field)) ?? [],
        ]);
    }

    /// <summary>
    /// Gets the language a user has chosen.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The culture, or <see langword="null"/>.</returns>
    public static string GetCulture(User user)
        => GetSection(user, CultureSection, "Culture");

    private static string GetField(User user, string field)
    {
        if (field == MoodleProfileTarget.Phone)
        {
            return user.PhoneNumber;
        }

        JsonNode node = user.Properties;

        foreach (var name in field.Split('.'))
        {
            node = (node as JsonObject)?[name];
        }

        return node?.ToJsonString();
    }

    private async Task SetFieldAsync(User user, MoodleProfileTarget target, JsonObject content)
    {
        if (target.Type is null)
        {
            user.PhoneNumber = content["Text"]?.GetValue<string>();

            return;
        }

        var type = await _customSettings.GetSettingsTypeAsync(target.Type);

        if (type is null)
        {
            return;
        }

        var settings = JObject.FromObject(await _customSettings.GetSettingsAsync(user, type));

        if (settings[target.Part] is not JsonObject part)
        {
            settings[target.Part] = part = [];
        }

        part[target.Field] = content.DeepClone();
        user.Properties[target.Type] = settings;
    }

    private async Task<string> GetCultureAsync(string language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return null;
        }

        _cultures ??= await _localization.GetSupportedCulturesAsync();

        // Moodle writes pt_br, and adds what a language pack is for, as in de_wp (German for companies).
        var name = language.Trim().Replace('_', '-');

        while (name.Length > 0)
        {
            if (_cultures.FirstOrDefault(culture => string.Equals(culture, name, StringComparison.OrdinalIgnoreCase)) is { Length: > 0 } culture)
            {
                return culture;
            }

            name = name.LastIndexOf('-') is > 0 and var end ? name[..end] : string.Empty;
        }

        return null;
    }

    // 99 stands for the time zone of the Moodle site, which is no choice of the person.
    private static string GetTimeZone(string timeZone)
        => !string.IsNullOrWhiteSpace(timeZone) && !double.TryParse(timeZone, NumberStyles.Float, CultureInfo.InvariantCulture, out _) && TimeZoneInfo.TryFindSystemTimeZoneById(timeZone.Trim(), out _)
            ? timeZone.Trim()
            : null;

    private static void SetSection(User user, string section, string property, string value)
    {
        if (value is null)
        {
            return;
        }

        if (user.Properties[section] is not JsonObject content)
        {
            user.Properties[section] = content = [];
        }

        content[property] = value;
    }

    private static string GetSection(User user, string section, string property)
        => (user.Properties[section] as JsonObject)?[property]?.ToString();

    private static string Text(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
