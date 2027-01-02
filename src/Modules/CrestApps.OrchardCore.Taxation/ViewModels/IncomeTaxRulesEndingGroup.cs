namespace CrestApps.OrchardCore.Taxation.ViewModels;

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
