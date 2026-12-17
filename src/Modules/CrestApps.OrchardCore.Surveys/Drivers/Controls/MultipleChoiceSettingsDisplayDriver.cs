using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Surveys.Core.Controls.MultipleChoice;
using CrestApps.OrchardCore.Surveys.Core.Drivers;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Surveys.Drivers.Controls;

/// <summary>
/// Edits the settings of MultipleChoice questions in the designer.
/// </summary>
public sealed class MultipleChoiceSettingsDisplayDriver : SurveyControlSettingsDisplayDriver<MultipleChoiceSettings>
{
    private static readonly LocalizationSource _cardNameSource = LocalizationSource.Create<MultipleChoiceSettingsDisplayDriver>("Multiple choice settings");

    /// <summary>
    /// Initializes a new instance of the <see cref="MultipleChoiceSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public MultipleChoiceSettingsDisplayDriver(IStringLocalizer<MultipleChoiceSettingsDisplayDriver> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    protected override string ControlType => SurveyControlNames.MultipleChoice;

    /// <inheritdoc />
    [JsonIgnore]
    protected override LocalizationSource CardName => _cardNameSource;
}
