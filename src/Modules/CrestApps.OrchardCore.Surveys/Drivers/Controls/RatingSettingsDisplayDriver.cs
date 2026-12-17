using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Surveys.Core.Controls.Rating;
using CrestApps.OrchardCore.Surveys.Core.Drivers;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Surveys.Drivers.Controls;

/// <summary>
/// Edits the settings of Rating questions in the designer.
/// </summary>
public sealed class RatingSettingsDisplayDriver : SurveyControlSettingsDisplayDriver<RatingSettings>
{
    private static readonly LocalizationSource _cardNameSource = LocalizationSource.Create<RatingSettingsDisplayDriver>("Rating settings");

    /// <summary>
    /// Initializes a new instance of the <see cref="RatingSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public RatingSettingsDisplayDriver(IStringLocalizer<RatingSettingsDisplayDriver> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    protected override string ControlType => SurveyControlNames.Rating;

    /// <inheritdoc />
    [JsonIgnore]
    protected override LocalizationSource CardName => _cardNameSource;
}
