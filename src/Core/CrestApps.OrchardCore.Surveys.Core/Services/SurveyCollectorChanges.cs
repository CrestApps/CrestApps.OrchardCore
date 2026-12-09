namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// The values a collector is saved with, as its edit page posts them: every value is written, so a caller that changes
/// only some of them starts from the collector's current values (see <see cref="SurveyCollectorEditor.ReadAsync"/>).
/// </summary>
public sealed class SurveyCollectorChanges
{
    /// <summary>
    /// Gets or sets the name staff see.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets when the collector opens, in the user's or the site's time zone, or <see langword="null"/>.
    /// </summary>
    public DateTime? Opens { get; set; }

    /// <summary>
    /// Gets or sets when the collector closes, in the user's or the site's time zone, or <see langword="null"/>.
    /// </summary>
    public DateTime? Closes { get; set; }

    /// <summary>
    /// Gets or sets the most completed responses the collector accepts, or <see langword="null"/>.
    /// </summary>
    public int? MaxResponses { get; set; }

    /// <summary>
    /// Gets or sets the hidden variables, one <c>name=value</c> per line.
    /// </summary>
    public string Variables { get; set; }

    /// <summary>
    /// Gets or sets the culture the collector presents the survey in, or <see langword="null"/>.
    /// </summary>
    public string Culture { get; set; }

    /// <summary>
    /// Gets or sets how many seconds a kiosk shows the ending before it starts again.
    /// </summary>
    public int KioskResetSeconds { get; set; } = 10;

    /// <summary>
    /// Gets or sets a new password respondents must enter, or <see langword="null"/> to keep the current one.
    /// </summary>
    public string Password { get; set; }

    /// <summary>
    /// Gets or sets whether to remove the password.
    /// </summary>
    public bool RemovePassword { get; set; }
}
