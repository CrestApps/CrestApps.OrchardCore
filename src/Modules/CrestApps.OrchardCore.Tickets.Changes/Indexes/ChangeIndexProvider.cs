using CrestApps.OrchardCore.Tickets.Models;
using OrchardCore.ContentManagement;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Tickets.Changes.Indexes;

/// <summary>
/// Maps the latest version of each change to its <see cref="ChangeIndex"/> row.
/// </summary>
public sealed class ChangeIndexProvider : IndexProvider<ContentItem>
{
    /// <inheritdoc/>
    public override void Describe(DescribeContext<ContentItem> context)
        => context.For<ChangeIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .When(item => item.Latest && item.Has<ChangePart>() && item.Has<TicketPart>())
            .Map(item =>
            {
                var change = item.GetOrCreate<ChangePart>();
                var ticket = item.GetOrCreate<TicketPart>();

                return new ChangeIndex
                {
                    ContentItemId = item.ContentItemId,
                    DeskId = ticket.DeskId,
                    Number = ticket.Number,
                    ChangeType = change.Type.ToString(),
                    State = change.State.ToString(),
                    Risk = change.Risk.ToString(),
                    PlannedStartUtc = change.PlannedStartUtc,
                    PlannedEndUtc = change.PlannedEndUtc,
                    IsTemplate = change.IsTemplate,
                };
            });
}
