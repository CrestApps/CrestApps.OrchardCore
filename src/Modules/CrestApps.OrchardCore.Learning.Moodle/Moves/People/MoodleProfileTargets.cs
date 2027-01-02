using CrestApps.OrchardCore.Learning.Moodle.Core;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Metadata.Settings;
using System.Globalization;
using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// Finds the fields of the users here, and writes the values of Moodle the way each field keeps them.
/// </summary>
internal sealed class MoodleProfileTargets
{
    private const string CustomUserSettings = "CustomUserSettings";

    private static readonly string[] _fieldTypes = ["TextField", "BooleanField", "NumericField", "DateField", "DateTimeField"];

    private readonly IContentDefinitionManager _definitions;

    private IReadOnlyList<MoodleProfileTarget> _targets;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleProfileTargets"/> class.
    /// </summary>
    /// <param name="definitions">The content definitions.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleProfileTargets(IContentDefinitionManager definitions, IStringLocalizer<MoodleProfileTargets> stringLocalizer)
    {
        _definitions = definitions;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the fields.
    /// </summary>
    /// <returns>The phone number and the fields of the custom user settings.</returns>
    public async Task<IReadOnlyList<MoodleProfileTarget>> ListAsync()
        => _targets ??=
        [
            new MoodleProfileTarget(null, null, null, "TextField", S["Phone number"]),
            .. (await _definitions.ListTypeDefinitionsAsync())
                .Where(type => type.GetStereotype() == CustomUserSettings)
                .OrderBy(type => type.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .SelectMany(type => type.Parts.SelectMany(part => part.PartDefinition.Fields
                    .Where(field => _fieldTypes.Contains(field.FieldDefinition.Name, StringComparer.Ordinal))
                    .Select(field => new MoodleProfileTarget(type.Name, part.Name, field.Name, field.FieldDefinition.Name, $"{type.DisplayName}: {field.DisplayName()}")))),
        ];

    /// <summary>
    /// Writes a value the way a field keeps it.
    /// </summary>
    /// <param name="target">The field.</param>
    /// <param name="value">The value in Moodle.</param>
    /// <returns>The content of the field, or <see langword="null"/> when the value is none the field can take.</returns>
    public static JsonObject Convert(MoodleProfileTarget target, MoodleProfileValue value)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(value);

        var text = value.DataType == "textarea" ? MoodleQuestionMapper.Plain(value.Value) : value.Value.Trim();
        DateTime? time = value.DataType == "datetime" && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var seconds) && Math.Abs(seconds) < 253_402_300_799
            ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime
            : DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var day) ? day : null;

        return target.FieldType switch
        {
            "TextField" => new JsonObject { ["Text"] = value.DataType == "datetime" ? time?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? text : text },
            "BooleanField" when text is "0" or "1" => new JsonObject { ["Value"] = text == "1" },
            "NumericField" when decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) => new JsonObject { ["Value"] = number },
            "DateField" when time is { } date => new JsonObject { ["Value"] = date.Date },
            "DateTimeField" when time is { } moment => new JsonObject { ["Value"] = moment },
            _ => null,
        };
    }
}
