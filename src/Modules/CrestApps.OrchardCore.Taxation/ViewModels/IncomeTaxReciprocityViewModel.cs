namespace CrestApps.OrchardCore.Taxation.ViewModels;

/// <summary>
/// The fields of an agreement between states.
/// </summary>
public class IncomeTaxReciprocityViewModel
{
    public string Work { get; set; }

    public string Home { get; set; }

    public string Certificate { get; set; }

    public DateOnly? EffectiveFrom { get; set; }

    public DateOnly? EffectiveTo { get; set; }
}
