using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Surveys.Core.Controls.Boolean;
using CrestApps.OrchardCore.Surveys.Core.Drivers;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Surveys.Drivers.Controls;

/// <summary>
/// Edits the settings of Boolean questions in the designer.
/// </summary>
public sealed class BooleanSettingsDisplayDriver : SurveyControlSettingsDisplayDriver<BooleanSettings>
{
    private static readonly LocalizationSource _cardNameSource = LocalizationSource.Create<BooleanSettingsDisplayDriver>("Yes or no settings");

    /// <summary>
    /// Initializes a new instance of the <see cref="BooleanSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public BooleanSettingsDisplayDriver(IStringLocalizer<BooleanSettingsDisplayDriver> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    protected override string ControlType => SurveyControlNames.Boolean;

    /// <inheritdoc />
    [JsonIgnore]
    protected override LocalizationSource CardName => _cardNameSource;
}
