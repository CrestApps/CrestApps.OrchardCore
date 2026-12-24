using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Surveys.Core.Controls.ConstantSum;
using CrestApps.OrchardCore.Surveys.Core.Drivers;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Surveys.Drivers.Controls;

/// <summary>
/// Edits the settings of ConstantSum questions in the designer.
/// </summary>
public sealed class ConstantSumSettingsDisplayDriver : SurveyControlSettingsDisplayDriver<ConstantSumSettings>
{
    private static readonly LocalizationSource _cardNameSource = LocalizationSource.Create<ConstantSumSettingsDisplayDriver>("Constant sum settings");

    /// <summary>
    /// Initializes a new instance of the <see cref="ConstantSumSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public ConstantSumSettingsDisplayDriver(IStringLocalizer<ConstantSumSettingsDisplayDriver> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    protected override string ControlType => SurveyControlNames.ConstantSum;

    /// <inheritdoc />
    [JsonIgnore]
    protected override LocalizationSource CardName => _cardNameSource;
}
