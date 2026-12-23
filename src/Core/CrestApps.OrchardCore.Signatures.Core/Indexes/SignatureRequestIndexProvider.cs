using CrestApps.OrchardCore.Signatures.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Signatures.Core.Indexes;

/// <summary>
/// Maps signature requests to their index.
/// </summary>
public sealed class SignatureRequestIndexProvider : IndexProvider<SignatureRequest>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SignatureRequestIndexProvider"/> class.
    /// </summary>
    public SignatureRequestIndexProvider()
    {
        CollectionName = SignaturesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<SignatureRequest> context)
        => context.For<SignatureRequestIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(request => new SignatureRequestIndex
            {
                ItemId = request.ItemId,
                OwnerKind = SignaturesIndexSchema.Fit(request.Owner.Kind, SignaturesIndexSchema.KindLength),
                OwnerId = SignaturesIndexSchema.Fit(request.Owner.Id, SignaturesIndexSchema.IdLength),
                Status = (int)request.Status,
                DocumentTitle = SignaturesIndexSchema.Fit(request.DocumentTitle, SignaturesIndexSchema.TextLength),
                SignerName = SignaturesIndexSchema.Fit(request.Signer?.Name, SignaturesIndexSchema.TextLength),
                SignerEmail = SignaturesIndexSchema.Fit(request.Signer?.Email?.ToLowerInvariant(), SignaturesIndexSchema.TextLength),
                SignerUserId = SignaturesIndexSchema.Fit(request.Evidence?.SignerUserId ?? request.Signer?.GetUserId(), SignaturesIndexSchema.IdLength),
                SignerPartyKind = SignaturesIndexSchema.Fit(request.Signer?.Party.Kind, SignaturesIndexSchema.KindLength),
                SignerPartyId = SignaturesIndexSchema.Fit(request.Signer?.Party.Id, SignaturesIndexSchema.IdLength),
                CreatedUtc = request.CreatedUtc,
                ExpiresUtc = request.ExpiresUtc,
            });
}
