using CrestApps.OrchardCore.Banking.AchOrigination.Core.Indexes;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.SourceAccess;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Indexes;

internal sealed class AchOriginatedEntryIndexProvider : IndexProvider<AchOriginatedEntry>
{
    public AchOriginatedEntryIndexProvider()
    {
        CollectionName = AchOriginationConstants.CollectionName;
    }

    public override void Describe(DescribeContext<AchOriginatedEntry> context)
    {
        context
            .For<AchOriginatedEntryIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(entry => new AchOriginatedEntryIndex
            {
                ItemId = entry.ItemId,
                FileId = entry.FileId,
                ProfileId = entry.ProfileId,
                OwnerKind = entry.OwnerKind,
                OwnerId = entry.OwnerId,
                SourceKind = entry.SourceKind,
                AccessKey = SourceAccessFilter.KeyOf(entry.SourceKind, entry.AccessScope),
                TraceNumber = entry.TraceNumber,
                BankAccountId = entry.BankAccountId,
                IsDebit = entry.IsDebit,
                IsPrenote = entry.IsPrenote,
                IsRejected = entry.IsRejected,
                ReturnCode = entry.ReturnCode,
                CreatedUtc = entry.CreatedUtc,
            });
    }
}
