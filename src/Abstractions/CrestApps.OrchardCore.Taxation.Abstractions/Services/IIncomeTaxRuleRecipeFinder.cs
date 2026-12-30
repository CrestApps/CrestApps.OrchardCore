namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// Finds the shipped recipe that has a tax's rule for a day, so whoever has to add the rule is pointed to it.
/// </summary>
public interface IIncomeTaxRuleRecipeFinder
{
    /// <summary>
    /// Finds the recipe with a rule of a tax in effect on a day.
    /// </summary>
    /// <param name="taxCode">The tax code, such as US-SS.</param>
    /// <param name="day">The day.</param>
    /// <param name="cancellationToken">The token to cancel with.</param>
    /// <returns>The recipe's name as the Recipes page shows it, or <see langword="null"/> when none is shipped.</returns>
    Task<string> FindAsync(string taxCode, DateOnly day, CancellationToken cancellationToken = default);
}
