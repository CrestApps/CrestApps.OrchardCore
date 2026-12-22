namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// A batch of a bank file, in the totals the bank's receipt repeats.
/// </summary>
public sealed class AchOriginatedBatch
{
    /// <summary>
    /// Gets or sets the batch's number in the file.
    /// </summary>
    public int Number { get; set; }

    /// <summary>
    /// Gets or sets the standard entry class, such as PPD.
    /// </summary>
    public string SecCode { get; set; }

    /// <summary>
    /// Gets or sets the company entry description.
    /// </summary>
    public string EntryDescription { get; set; }

    /// <summary>
    /// Gets or sets the day the entries should settle.
    /// </summary>
    public DateOnly EffectiveDate { get; set; }

    /// <summary>
    /// Gets or sets how many entries the batch has, offset entries included.
    /// </summary>
    public int EntryCount { get; set; }

    /// <summary>
    /// Gets or sets the total of the credits, offset entries included.
    /// </summary>
    public decimal TotalCredits { get; set; }

    /// <summary>
    /// Gets or sets the total of the debits, offset entries included.
    /// </summary>
    public decimal TotalDebits { get; set; }
}
