namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// What a section that shows what comes next finds in the items of a type.
/// </summary>
/// <param name="Field">The name of the field with the date, or <see langword="null"/> when the type has none.</param>
/// <param name="IsText">Whether that is a text field.</param>
/// <param name="Items">How many items there are.</param>
/// <param name="Undated">How many of them have no date, or one that can't be read.</param>
/// <param name="Over">How many of them are over.</param>
internal sealed record StarterDesignDates(string Field, bool IsText, int Items, int Undated, int Over);
