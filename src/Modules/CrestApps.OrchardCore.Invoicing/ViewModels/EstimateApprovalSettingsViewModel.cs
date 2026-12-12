namespace CrestApps.OrchardCore.Invoicing.ViewModels;

/// <summary>
/// The editor of the thresholds from which an estimate needs approval.
/// </summary>
public class EstimateApprovalSettingsViewModel
{
    public decimal? MinimumMarginPercent { get; set; }

    public decimal? MaximumDiscountPercent { get; set; }
}
