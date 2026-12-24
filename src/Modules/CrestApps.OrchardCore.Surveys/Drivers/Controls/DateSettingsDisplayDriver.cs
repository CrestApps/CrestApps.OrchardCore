using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Surveys.Core.Controls;
using CrestApps.OrchardCore.Surveys.Core.Controls.Date;
using CrestApps.OrchardCore.Surveys.Core.Drivers;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Surveys.Drivers.Controls;

/// <summary>
/// Edits the settings of Date questions in the designer.
/// </summary>
public sealed class DateSettingsDisplayDriver : SurveyControlSettingsDisplayDriver<DateSettings>
{
    private static readonly LocalizationSource _cardNameSource = LocalizationSource.Create<DateSettingsDisplayDriver>("Date and time settings");

    /// <summary>
    /// Initializes a new instance of the <see cref="DateSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public DateSettingsDisplayDriver(IStringLocalizer<DateSettingsDisplayDriver> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    protected override string ControlType => SurveyControlNames.Date;

    /// <inheritdoc />
    [JsonIgnore]
    protected override LocalizationSource CardName => _cardNameSource;

    /// <inheritdoc />
    protected override Task UpdateSettingsAsync(SurveyQuestion question, DateSettings settings, UpdateEditorContext context)
    {
        // Earliest and Latest were entered in the inputs of the saved mode. When the mode changes, a date and time carries
        // both parts, so the one the new mode asks for is kept; a date alone or a time alone (bound to today's date) holds
        // no value of another mode, so the limits are cleared rather than turned into today or midnight.
        var savedMode = question.GetSettings<DateSettings>().Mode;

        if (settings.Mode != savedMode && savedMode != DateMode.DateTime)
        {
            settings.Min = null;
            settings.Max = null;

            return Task.CompletedTask;
        }

        // Earliest and Latest keep only the part the mode asks for: a time posted on its own is bound to today's date.
        settings.Min = settings.Min is { } min ? DateControlHandler.Normalize(min, settings.Mode) : null;
        settings.Max = settings.Max is { } max ? DateControlHandler.Normalize(max, settings.Mode) : null;

        return Task.CompletedTask;
    }
}
