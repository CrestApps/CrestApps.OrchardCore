namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// A batch of entries to write to a bank file.
/// </summary>
public sealed class AchFileCreateBatch
{
    /// <summary>
    /// Gets or sets the standard entry class: PPD for people, CCD for businesses, WEB for authorizations given online.
    /// </summary>
    public string SecCode { get; set; }

    /// <summary>
    /// Gets or sets the company entry description; empty for the profile's.
    /// </summary>
    public string EntryDescription { get; set; }

    /// <summary>
    /// Gets or sets the day the entries should settle, a banking day.
    /// </summary>
    public DateOnly EffectiveDate { get; set; }

    /// <summary>
    /// Gets or sets the entries.
    /// </summary>
    public IList<AchFileCreateEntry> Entries { get; set; } = [];
}
