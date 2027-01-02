using CrestApps.OrchardCore.Consent.StopRequests;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Consent.Core.Indexes;

/// <summary>
/// Maps the messages that may be a request to stop to <see cref="StopRequestIndex"/>.
/// </summary>
public sealed class StopRequestIndexProvider : IndexProvider<StopRequest>
{
    /// <inheritdoc/>
    public override void Describe(DescribeContext<StopRequest> context)
        => context.For<StopRequestIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(request => new StopRequestIndex
            {
                ItemId = request.ItemId,
                Address = request.Address,
                State = request.State,
                ReceivedUtc = request.ReceivedUtc,
            });
}
