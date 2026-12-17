using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Surveys.Core.Controls.FileUpload;
using CrestApps.OrchardCore.Surveys.Core.Drivers;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Surveys.Drivers.Controls;

/// <summary>
/// Edits the settings of FileUpload questions in the designer.
/// </summary>
public sealed class FileUploadSettingsDisplayDriver : SurveyControlSettingsDisplayDriver<FileUploadSettings>
{
    private static readonly LocalizationSource _cardNameSource = LocalizationSource.Create<FileUploadSettingsDisplayDriver>("File upload settings");

    /// <summary>
    /// Initializes a new instance of the <see cref="FileUploadSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public FileUploadSettingsDisplayDriver(IStringLocalizer<FileUploadSettingsDisplayDriver> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    protected override string ControlType => SurveyControlNames.FileUpload;

    /// <inheritdoc />
    [JsonIgnore]
    protected override LocalizationSource CardName => _cardNameSource;
}
