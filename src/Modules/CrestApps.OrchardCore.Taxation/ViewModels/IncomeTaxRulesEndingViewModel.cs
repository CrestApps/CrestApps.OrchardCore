namespace CrestApps.OrchardCore.Taxation.ViewModels;

/// <summary>
/// The banner about income tax rules that end soon.
/// </summary>
public class IncomeTaxRulesEndingViewModel
{
    /// <summary>
    /// Gets or sets the taxes, by last day and recipe.
    /// </summary>
    public IReadOnlyList<IncomeTaxRulesEndingGroup> Groups { get; set; } = [];

    /// <summary>
    /// Gets or sets whether it links to the income tax rules.
    /// </summary>
    public bool LinksToRules { get; set; }

    /// <summary>
    /// Gets or sets whether it links to 'Payroll tax updates', where the next rules are added.
    /// </summary>
    public bool LinksToUpdates { get; set; }
}
