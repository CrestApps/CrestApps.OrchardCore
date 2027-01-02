namespace CrestApps.OrchardCore.Skills.Services;

/// <summary>
/// Writes a certificate that another system issued, as it was. Nobody is told, no number of this site is used, and no
/// reminder whose day has passed follows. A reminder that is still to come is sent on its day.
/// </summary>
public interface ICertificateImporter
{
    /// <summary>
    /// Writes a certificate. Writing the same one again (the same certification, source and id in the source) updates it.
    /// </summary>
    /// <param name="import">The certificate.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The certificate here, or why it was refused.</returns>
    Task<CertificateImportResult> ImportAsync(CertificateImport import, CancellationToken cancellationToken = default);
}
