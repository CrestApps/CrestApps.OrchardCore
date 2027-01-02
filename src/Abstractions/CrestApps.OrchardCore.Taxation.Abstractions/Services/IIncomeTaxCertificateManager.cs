using CrestApps.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// Manages the withholding certificates, so their handlers run.
/// </summary>
public interface IIncomeTaxCertificateManager : ICatalogManager<IncomeTaxCertificate>
{
    /// <summary>
    /// Lists every certificate, every version.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The certificates.</returns>
    Task<IReadOnlyList<IncomeTaxCertificate>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the election fields of every jurisdiction on a day: those of the certificates, and the sets modules register for
    /// jurisdictions with no certificate.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The field sets.</returns>
    Task<IncomeTaxElectionOptions> GetElectionsAsync(DateOnly date, CancellationToken cancellationToken = default);
}
