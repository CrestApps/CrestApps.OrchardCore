using CrestApps.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// The default <see cref="IIncomeTaxCertificateManager"/>.
/// </summary>
public sealed class IncomeTaxCertificateManager : CatalogManager<IncomeTaxCertificate>, IIncomeTaxCertificateManager
{
    private readonly IncomeTaxCertificateStore _store;
    private readonly IncomeTaxElectionOptions _registered;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxCertificateManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="registered">The field sets modules register.</param>
    /// <param name="logger">The logger.</param>
    public IncomeTaxCertificateManager(
        IncomeTaxCertificateStore store,
        IEnumerable<ICatalogEntryHandler<IncomeTaxCertificate>> handlers,
        IOptions<IncomeTaxElectionOptions> registered,
        ILogger<CatalogManager<IncomeTaxCertificate>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
        _registered = registered.Value;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IncomeTaxCertificate>> ListAsync(CancellationToken cancellationToken = default)
        => [.. await _store.GetAllAsync(cancellationToken)];

    /// <inheritdoc />
    public async Task<IncomeTaxElectionOptions> GetElectionsAsync(DateOnly date, CancellationToken cancellationToken = default)
        => Merge(_registered, await ListAsync(cancellationToken), date);

    /// <summary>
    /// Puts the certificates of a day with the field sets modules register; a certificate takes the place of a set for the
    /// same jurisdictions.
    /// </summary>
    /// <param name="registered">The registered field sets.</param>
    /// <param name="certificates">The certificates, every version.</param>
    /// <param name="date">The day.</param>
    /// <returns>The field sets.</returns>
    public static IncomeTaxElectionOptions Merge(IncomeTaxElectionOptions registered, IEnumerable<IncomeTaxCertificate> certificates, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(registered);
        ArgumentNullException.ThrowIfNull(certificates);

        var merged = new IncomeTaxElectionOptions();
        var sets = certificates.Where(certificate => certificate.AppliesOn(date)).OrderBy(certificate => certificate.Jurisdiction, StringComparer.Ordinal).Select(certificate => certificate.ToFieldSet()).ToList();

        foreach (var set in registered.FieldSets.Where(set => !sets.Any(own => string.Equals(own.Jurisdiction, set.Jurisdiction, StringComparison.OrdinalIgnoreCase))).Concat(sets))
        {
            merged.FieldSets.Add(set);
        }

        return merged;
    }
}
