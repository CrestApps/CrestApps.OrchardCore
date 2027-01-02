using CrestApps.OrchardCore.Taxation.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Maps withholding certificates to <see cref="IncomeTaxCertificateIndex"/> rows.
/// </summary>
public sealed class IncomeTaxCertificateIndexProvider : IndexProvider<IncomeTaxCertificate>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxCertificateIndexProvider"/> class.
    /// </summary>
    public IncomeTaxCertificateIndexProvider()
    {
        CollectionName = TaxationConstants.IncomeTaxCollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<IncomeTaxCertificate> context)
    {
        context
            .For<IncomeTaxCertificateIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(certificate => new IncomeTaxCertificateIndex
            {
                ItemId = certificate.ItemId,
                Jurisdiction = certificate.Jurisdiction,
            });
    }
}
