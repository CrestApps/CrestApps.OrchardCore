namespace CrestApps.OrchardCore.Banking.Disbursements.Models;

/// <summary>
/// What importing a return or change file did.
/// </summary>
public sealed class DisbursementImportResult
{
    /// <summary>
    /// Gets or sets how many disbursements were marked returned.
    /// </summary>
    public int Returned { get; set; }

    /// <summary>
    /// Gets or sets how many bank accounts were corrected.
    /// </summary>
    public int Corrected { get; set; }

    /// <summary>
    /// Gets or sets how many of the corrected bank accounts must be checked before money goes to them.
    /// </summary>
    public int AccountsToCheck { get; set; }

    /// <summary>
    /// Gets or sets what could not be read or applied, and why: lines that matched nothing, dishonored returns, and
    /// controls that do not match the file. Only the first ones are kept.
    /// </summary>
    public List<string> Problems { get; set; } = [];

    /// <summary>
    /// Gets or sets how many problems there are beyond those in <see cref="Problems"/>.
    /// </summary>
    public int MoreProblems { get; set; }
}
