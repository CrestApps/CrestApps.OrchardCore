using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// The agreements between states not to tax each other's residents on wages, which country packs register.
/// </summary>
public sealed class IncomeTaxReciprocityOptions
{
    /// <summary>
    /// The election field, on the certificate of the state a person works in, that says their certificate of nonresidence
    /// is on file.
    /// </summary>
    public const string CertificateFieldName = "ReciprocityCertificate";

    /// <summary>
    /// Gets the agreements.
    /// </summary>
    public IList<IncomeTaxReciprocity> Agreements { get; } = [];

    /// <summary>
    /// Finds the agreement that leaves the tax on wages to the state a person lives in.
    /// </summary>
    /// <param name="home">The state the person lives in.</param>
    /// <param name="work">The state the person works in.</param>
    /// <param name="payDate">The pay date.</param>
    /// <returns>The agreement, or <see langword="null"/>.</returns>
    public IncomeTaxReciprocity Find(string home, string work, DateOnly payDate)
        => Agreements.FirstOrDefault(agreement => string.Equals(agreement.Home, home, StringComparison.OrdinalIgnoreCase)
            && string.Equals(agreement.Work, work, StringComparison.OrdinalIgnoreCase)
            && (agreement.EffectiveFrom is null || agreement.EffectiveFrom <= payDate)
            && (agreement.EffectiveTo is null || agreement.EffectiveTo >= payDate));
}
