using CrestApps.OrchardCore.ProfessionalServices.Services;

namespace CrestApps.OrchardCore.ProfessionalServices.ViewModels;

/// <summary>
/// The Get Started page.
/// </summary>
public class ProfessionalServicesGetStartedViewModel
{
    public IReadOnlyList<ProfessionalServicesChecklistItem> Items { get; set; } = [];

    /// <summary>
    /// Gets how many steps are done.
    /// </summary>
    public int DoneCount => Items.Count(item => item.IsDone);

    /// <summary>
    /// Gets how many steps there are.
    /// </summary>
    public int Count => Items.Count;
}
