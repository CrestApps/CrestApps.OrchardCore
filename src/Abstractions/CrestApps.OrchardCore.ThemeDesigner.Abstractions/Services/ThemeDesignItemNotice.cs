namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Why a live template or site resource changes nothing.
/// </summary>
public enum ThemeDesignItemNotice
{
    /// <summary>
    /// It is in effect.
    /// </summary>
    None,

    /// <summary>
    /// The Admin Templates feature is off, so no admin template is used.
    /// </summary>
    AdminTemplatesOff,

    /// <summary>
    /// The resource is turned off.
    /// </summary>
    TurnedOff,

    /// <summary>
    /// The resource is kept for themes that aren't active.
    /// </summary>
    OtherTheme,
}
