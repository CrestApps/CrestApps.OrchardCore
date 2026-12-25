using CrestApps.OrchardCore.Psa.Services;

namespace CrestApps.OrchardCore.Psa.ViewModels;

/// <summary>
/// The Get Started page.
/// </summary>
public class PsaGetStartedViewModel
{
    public IReadOnlyList<PsaChecklistItem> Items { get; set; } = [];

    /// <summary>
    /// Gets how many steps are done.
    /// </summary>
    public int DoneCount => Items.Count(item => item.IsDone);

    /// <summary>
    /// Gets how many steps there are.
    /// </summary>
    public int Count => Items.Count;
}
