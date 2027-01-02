namespace CrestApps.OrchardCore.Invoicing.ViewModels;

/// <summary>
/// A price tier row of a usage charge.
/// </summary>
public class UsageTierEditViewModel
{
    public decimal? UpTo { get; set; }

    public decimal? UnitPrice { get; set; }
}
