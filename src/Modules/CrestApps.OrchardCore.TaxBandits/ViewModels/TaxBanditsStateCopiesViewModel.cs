namespace CrestApps.OrchardCore.TaxBandits.ViewModels;

/// <summary>
/// The states of a filing's Forms W-2 or 1099-NEC, each with where its copies stand.
/// </summary>
public class TaxBanditsStateCopiesViewModel
{
    /// <summary>
    /// Gets or sets the filing's id.
    /// </summary>
    public string FilingId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the states get corrections of copies that were filed.
    /// </summary>
    public bool IsCorrection { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the forms are Forms 1099-NEC, not W-2.
    /// </summary>
    public bool IsContractors { get; set; }

    /// <summary>
    /// Gets or sets the states.
    /// </summary>
    public IReadOnlyList<TaxBanditsStateCopiesRow> States { get; set; } = [];
}
