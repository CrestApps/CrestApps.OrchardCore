namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// The kinds of return addenda, each with its own layout.
/// </summary>
public enum AchReturnKind
{
    /// <summary>
    /// A return from the receiving bank (R01 to R53, R80 to R85).
    /// </summary>
    Return,

    /// <summary>
    /// A return the originating bank dishonors (R61, R62, R67 to R70).
    /// </summary>
    Dishonored,

    /// <summary>
    /// A dishonored return the receiving bank contests (R71 to R77).
    /// </summary>
    Contested,
}
