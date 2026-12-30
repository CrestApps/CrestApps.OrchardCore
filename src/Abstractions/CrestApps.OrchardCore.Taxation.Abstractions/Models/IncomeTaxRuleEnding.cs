namespace CrestApps.OrchardCore.Taxation.Models;

/// <summary>
/// A tax somebody on the site needs, whose rules end soon, or have ended, with nothing for the next day.
/// </summary>
/// <param name="TaxCode">The tax code, such as US-SS.</param>
/// <param name="Name">The name of the tax's last rule.</param>
/// <param name="Jurisdiction">The jurisdiction.</param>
/// <param name="LastDay">The last pay date the tax can be worked out for.</param>
/// <param name="RecipeName">The shipped recipe with the rules of the next day, as the Recipes page shows it, or <see langword="null"/>.</param>
public sealed record IncomeTaxRuleEnding(string TaxCode, string Name, string Jurisdiction, DateOnly LastDay, string RecipeName);
