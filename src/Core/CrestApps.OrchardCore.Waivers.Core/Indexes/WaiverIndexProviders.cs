using CrestApps.OrchardCore.Waivers.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Waivers.Core.Indexes;

/// <summary>
/// Maps waiver documents to their index.
/// </summary>
public sealed class WaiverDocumentIndexProvider : IndexProvider<WaiverDocument>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WaiverDocumentIndexProvider"/> class.
    /// </summary>
    public WaiverDocumentIndexProvider()
    {
        CollectionName = WaiversConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<WaiverDocument> context)
        => context.For<WaiverDocumentIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(document => new WaiverDocumentIndex
            {
                ItemId = document.ItemId,
                Name = WaiversIndexSchema.Fit(document.Name, WaiversIndexSchema.NameLength),
                IsActive = document.IsActive,
            });
}

/// <summary>
/// Maps waiver signatures to their index.
/// </summary>
public sealed class WaiverSignatureIndexProvider : IndexProvider<WaiverSignature>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WaiverSignatureIndexProvider"/> class.
    /// </summary>
    public WaiverSignatureIndexProvider()
    {
        CollectionName = WaiversConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<WaiverSignature> context)
        => context.For<WaiverSignatureIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(signature => new WaiverSignatureIndex
            {
                ItemId = signature.ItemId,
                WaiverId = signature.DocumentId,
                PartyKind = WaiversIndexSchema.Fit(signature.SignedFor.Kind, WaiversIndexSchema.KindLength),
                PartyId = WaiversIndexSchema.Fit(signature.SignedFor.Id, WaiversIndexSchema.IdLength),
                SignedForName = WaiversIndexSchema.Fit(signature.SignedForName, WaiversIndexSchema.NameLength),
                SignerUserId = WaiversIndexSchema.Fit(signature.SignerUserId, WaiversIndexSchema.IdLength),
                SignerName = WaiversIndexSchema.Fit(signature.SignerName, WaiversIndexSchema.NameLength),
                VersionNumber = signature.VersionNumber,
                SignedUtc = signature.SignedUtc,
                IsWithdrawn = signature.WithdrawnUtc.HasValue,
            });
}
