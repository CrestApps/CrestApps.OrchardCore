namespace CrestApps.OrchardCore.OfficeEvaluation.Tasks;

/// <summary>
/// A change the site makes by itself after another one.
/// </summary>
/// <param name="After">The change that leads to it. Without it, the site did not make the other one by itself.</param>
/// <param name="Change">What the site changes then.</param>
public sealed record SiteChange(ExpectedChange After, ExpectedChange Change);
