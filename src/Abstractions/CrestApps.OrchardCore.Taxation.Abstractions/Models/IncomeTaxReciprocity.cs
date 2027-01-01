using CrestApps.Core;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Taxation.Models;

/// <summary>
/// An agreement by which a state doesn't tax the wages of another state's residents who work in it: with the person's
/// certificate on file, only the state they live in withholds. It covers the state's tax, not a county's or a city's. The
/// agreements ship as a recipe and are edited on the site, like the income tax rules.
/// </summary>
public sealed class IncomeTaxReciprocity : CatalogItem, IModifiedUtcAwareModel
{
    /// <summary>
    /// The election field, on the certificate of the state a person works in, that says their certificate of nonresidence
    /// is on file.
    /// </summary>
    public const string CertificateFieldName = "ReciprocityCertificate";

    /// <summary>
    /// Gets or sets the state the person lives in, such as <c>US-PA</c>.
    /// </summary>
    public string Home { get; set; }

    /// <summary>
    /// Gets or sets the state the person works in, such as <c>US-NJ</c>.
    /// </summary>
    public string Work { get; set; }

    /// <summary>
    /// Gets or sets the form the person gives the employer, such as <c>NJ-165</c>, or <see langword="null"/>.
    /// </summary>
    public string Certificate { get; set; }

    /// <summary>
    /// Gets or sets the first pay date the agreement applies to, or <see langword="null"/> when it always has.
    /// </summary>
    public DateOnly? EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets the last pay date the agreement applies to, or <see langword="null"/>.
    /// </summary>
    public DateOnly? EffectiveTo { get; set; }

    /// <summary>
    /// Gets or sets the id of the official document the agreement comes from, in the source register that ships with the
    /// rules, or <see langword="null"/>.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets where in the document the agreement is, such as <c>8</c>.
    /// </summary>
    public string SourcePage { get; set; }

    /// <summary>
    /// Gets or sets when it was added.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc />
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets whether the agreement leaves the tax on wages to the state a person lives in.
    /// </summary>
    /// <param name="home">The state the person lives in.</param>
    /// <param name="work">The state the person works in.</param>
    /// <param name="payDate">The pay date.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool Covers(string home, string work, DateOnly payDate)
        => string.Equals(Home, home, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Work, work, StringComparison.OrdinalIgnoreCase)
            && (EffectiveFrom is null || EffectiveFrom <= payDate)
            && (EffectiveTo is null || EffectiveTo >= payDate);
}
