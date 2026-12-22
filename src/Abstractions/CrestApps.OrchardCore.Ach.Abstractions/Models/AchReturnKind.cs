namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// The kinds of return addenda, each with its own layout.
/// </summary>
public enum AchReturnKind
{
    /// <summary>
    /// A return from the receiving bank: any code outside R61 to R79.
    /// </summary>
    Return,

    /// <summary>
    /// A return the originating bank dishonors (R61 to R70).
    /// </summary>
    Dishonored,

    /// <summary>
    /// A dishonored return the receiving bank contests (R71 to R79).
    /// </summary>
    Contested,
}
