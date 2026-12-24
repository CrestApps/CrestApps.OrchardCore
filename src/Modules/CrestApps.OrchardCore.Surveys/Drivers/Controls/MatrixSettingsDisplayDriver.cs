using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Surveys.Core.Controls.Matrix;
using CrestApps.OrchardCore.Surveys.Core.Drivers;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Surveys.Drivers.Controls;

/// <summary>
/// Edits the settings of Matrix questions in the designer.
/// </summary>
public sealed class MatrixSettingsDisplayDriver : SurveyControlSettingsDisplayDriver<MatrixSettings>
{
    private static readonly LocalizationSource _cardNameSource = LocalizationSource.Create<MatrixSettingsDisplayDriver>("Matrix settings");

    /// <summary>
    /// Initializes a new instance of the <see cref="MatrixSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public MatrixSettingsDisplayDriver(IStringLocalizer<MatrixSettingsDisplayDriver> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    protected override string ControlType => SurveyControlNames.Matrix;

    /// <inheritdoc />
    [JsonIgnore]
    protected override LocalizationSource CardName => _cardNameSource;
}
