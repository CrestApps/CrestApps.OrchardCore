using CrestApps.OrchardCore.Consent.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Consent.Core.Indexes;

/// <summary>
/// Maps the recorded changes to <see cref="ConsentChangeRecordIndex"/>.
/// </summary>
public sealed class ConsentChangeRecordIndexProvider : IndexProvider<ConsentChangeRecord>
{
    /// <inheritdoc/>
    public override void Describe(DescribeContext<ConsentChangeRecord> context)
        => context.For<ConsentChangeRecordIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(record => new ConsentChangeRecordIndex
            {
                Address = record.Notice.Address,
                HonoredUtc = record.Notice.HonoredUtc,
            });
}
