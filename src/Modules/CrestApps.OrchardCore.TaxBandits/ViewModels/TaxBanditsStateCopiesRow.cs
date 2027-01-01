using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.TaxBandits.ViewModels;

/// <summary>
/// One state in the list of a filing's states.
/// </summary>
public class TaxBanditsStateCopiesRow
{
    /// <summary>
    /// Gets or sets the state's two letters.
    /// </summary>
    public string State { get; set; }

    /// <summary>
    /// Gets or sets how many people have an amount of the state.
    /// </summary>
    public int Forms { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the copies are sent from a page of their own.
    /// </summary>
    public bool HasPage { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the copies go with the state's yearly form.
    /// </summary>
    public bool GoesWithForm { get; set; }

    /// <summary>
    /// Gets or sets the filing of that form, or <see langword="null"/> when it isn't prepared yet.
    /// </summary>
    public string FormFilingId { get; set; }

    /// <summary>
    /// Gets or sets the last submission of the copies, or <see langword="null"/>. A test counts only when nothing else was sent.
    /// </summary>
    public EFileSubmission Last { get; set; }
}
