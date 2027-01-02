namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Why no page gets an item.
/// </summary>
public enum ThemeDesignItemNotice
{
    /// <summary>
    /// Pages get it.
    /// </summary>
    None,

    /// <summary>
    /// It is turned off.
    /// </summary>
    TurnedOff,

    /// <summary>
    /// It is kept for themes that aren't active.
    /// </summary>
    OtherTheme,

    /// <summary>
    /// The feature that brings its kind is off.
    /// </summary>
    UnknownKind,
}
