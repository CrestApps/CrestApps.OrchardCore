using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using OrchardCore.Documents;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// The document that keeps the agreements' migration reports.
/// </summary>
public sealed class AgreementShapeDocument : global::OrchardCore.Data.Documents.Document
{
    /// <summary>
    /// Gets or sets the last report of the entitlements step.
    /// </summary>
    public AgreementEntitlementsReport Entitlements { get; set; }

    /// <summary>
    /// Gets or sets whether the entitlements step has been verified once; it stays verified.
    /// </summary>
    public bool EntitlementsVerified { get; set; }

    /// <summary>
    /// Gets or sets the last report of the coverage step.
    /// </summary>
    public AgreementCoverageReport Coverage { get; set; }

    /// <summary>
    /// Gets or sets whether the coverage step has been verified once; it stays verified.
    /// </summary>
    public bool CoverageVerified { get; set; }
}

/// <summary>
/// Keeps the agreements' migration reports in a document of the tenant.
/// </summary>
public sealed class AgreementShapeState : IAgreementShapeState
{
    private readonly IDocumentManager<AgreementShapeDocument> _documents;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementShapeState"/> class.
    /// </summary>
    /// <param name="documents">The documents.</param>
    public AgreementShapeState(IDocumentManager<AgreementShapeDocument> documents)
    {
        _documents = documents;
    }

    /// <inheritdoc/>
    public async Task<bool> EntitlementsVerifiedAsync()
        => (await _documents.GetOrCreateImmutableAsync()).EntitlementsVerified;

    /// <inheritdoc/>
    public async Task<bool> CoverageVerifiedAsync()
        => (await _documents.GetOrCreateImmutableAsync()).CoverageVerified;

    /// <inheritdoc/>
    public async Task<AgreementEntitlementsReport> GetEntitlementsReportAsync()
        => (await _documents.GetOrCreateImmutableAsync()).Entitlements;

    /// <inheritdoc/>
    public async Task<AgreementCoverageReport> GetCoverageReportAsync()
        => (await _documents.GetOrCreateImmutableAsync()).Coverage;

    /// <inheritdoc/>
    public async Task SaveEntitlementsReportAsync(AgreementEntitlementsReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var document = await _documents.GetOrCreateMutableAsync();
        document.Entitlements = report;
        document.EntitlementsVerified |= report.Verified;
        await _documents.UpdateAsync(document);
    }

    /// <inheritdoc/>
    public async Task SaveCoverageReportAsync(AgreementCoverageReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var document = await _documents.GetOrCreateMutableAsync();
        document.Coverage = report;
        document.CoverageVerified |= report.Verified;
        await _documents.UpdateAsync(document);
    }
}
