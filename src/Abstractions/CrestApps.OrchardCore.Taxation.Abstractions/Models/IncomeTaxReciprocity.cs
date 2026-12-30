namespace CrestApps.OrchardCore.Taxation.Models;

/// <summary>
/// An agreement by which a state doesn't tax the wages of another state's residents who work in it.
/// </summary>
/// <param name="Home">The state the person lives in, such as <c>US-PA</c>.</param>
/// <param name="Work">The state the person works in, such as <c>US-NJ</c>.</param>
/// <param name="Certificate">The form the person gives the employer, such as <c>NJ-165</c>.</param>
public sealed record IncomeTaxReciprocity(string Home, string Work, string Certificate)
{
    /// <summary>
    /// Gets the first day the agreement applies, or <see langword="null"/>.
    /// </summary>
    public DateOnly? EffectiveFrom { get; init; }

    /// <summary>
    /// Gets the last day the agreement applies, or <see langword="null"/>.
    /// </summary>
    public DateOnly? EffectiveTo { get; init; }
}
