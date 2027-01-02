namespace CrestApps.OrchardCore.Expenses.ViewModels;

/// <summary>The editor of a mileage rate.</summary>
public class MileageRateViewModel
{
    public string Name { get; set; }

    public DateOnly EffectiveFrom { get; set; }

    public decimal RatePerUnit { get; set; }

    public string Unit { get; set; }

    public string Currency { get; set; }
}
