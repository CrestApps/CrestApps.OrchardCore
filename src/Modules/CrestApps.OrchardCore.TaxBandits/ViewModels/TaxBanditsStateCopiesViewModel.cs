namespace CrestApps.OrchardCore.TaxBandits.ViewModels;

/// <summary>
/// The states of a filing's Forms W-2, each with where its copies stand.
/// </summary>
public class TaxBanditsStateCopiesViewModel
{
    /// <summary>
    /// Gets or sets the filing's id.
    /// </summary>
    public string FilingId { get; set; }

    /// <summary>
    /// Gets or sets the states.
    /// </summary>
    public IReadOnlyList<TaxBanditsStateCopiesRow> States { get; set; } = [];
}
