using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Surveys.Core.Controls.SingleChoice;
using CrestApps.OrchardCore.Surveys.Core.Drivers;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Surveys.Drivers.Controls;

/// <summary>
/// Edits the settings of SingleChoice questions in the designer.
/// </summary>
public sealed class SingleChoiceSettingsDisplayDriver : SurveyControlSettingsDisplayDriver<SingleChoiceSettings>
{
    private static readonly LocalizationSource _cardNameSource = LocalizationSource.Create<SingleChoiceSettingsDisplayDriver>("Single choice settings");

    /// <summary>
    /// Initializes a new instance of the <see cref="SingleChoiceSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public SingleChoiceSettingsDisplayDriver(IStringLocalizer<SingleChoiceSettingsDisplayDriver> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    protected override string ControlType => SurveyControlNames.SingleChoice;

    /// <inheritdoc />
    [JsonIgnore]
    protected override LocalizationSource CardName => _cardNameSource;
}
