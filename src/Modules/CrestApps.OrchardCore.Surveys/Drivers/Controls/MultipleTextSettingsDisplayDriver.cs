using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Surveys.Core.Controls.MultipleText;
using CrestApps.OrchardCore.Surveys.Core.Drivers;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Surveys.Drivers.Controls;

/// <summary>
/// Edits the settings of MultipleText questions in the designer.
/// </summary>
public sealed class MultipleTextSettingsDisplayDriver : SurveyControlSettingsDisplayDriver<MultipleTextSettings>
{
    private static readonly LocalizationSource _cardNameSource = LocalizationSource.Create<MultipleTextSettingsDisplayDriver>("Multiple text settings");

    /// <summary>
    /// Initializes a new instance of the <see cref="MultipleTextSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public MultipleTextSettingsDisplayDriver(IStringLocalizer<MultipleTextSettingsDisplayDriver> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    protected override string ControlType => SurveyControlNames.MultipleText;

    /// <inheritdoc />
    [JsonIgnore]
    protected override LocalizationSource CardName => _cardNameSource;
}
