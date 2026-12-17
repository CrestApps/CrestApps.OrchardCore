using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Surveys.Core.Controls.LongText;
using CrestApps.OrchardCore.Surveys.Core.Drivers;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Surveys.Drivers.Controls;

/// <summary>
/// Edits the settings of LongText questions in the designer.
/// </summary>
public sealed class LongTextSettingsDisplayDriver : SurveyControlSettingsDisplayDriver<LongTextSettings>
{
    private static readonly LocalizationSource _cardNameSource = LocalizationSource.Create<LongTextSettingsDisplayDriver>("Long text settings");

    /// <summary>
    /// Initializes a new instance of the <see cref="LongTextSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public LongTextSettingsDisplayDriver(IStringLocalizer<LongTextSettingsDisplayDriver> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    protected override string ControlType => SurveyControlNames.LongText;

    /// <inheritdoc />
    [JsonIgnore]
    protected override LocalizationSource CardName => _cardNameSource;
}
