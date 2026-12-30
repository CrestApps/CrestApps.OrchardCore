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

/// <summary>
/// The taxes that end on one day and that one recipe continues.
/// </summary>
public class IncomeTaxRulesEndingGroup
{
    /// <summary>
    /// Gets or sets the last pay date the taxes can be worked out for.
    /// </summary>
    public DateOnly LastDay { get; set; }

    /// <summary>
    /// Gets or sets the shipped recipe with the next rules, as the Recipes page shows it, or <see langword="null"/>.
    /// </summary>
    public string RecipeName { get; set; }

    /// <summary>
    /// Gets or sets the tax codes.
    /// </summary>
    public IReadOnlyList<string> TaxCodes { get; set; } = [];
}
