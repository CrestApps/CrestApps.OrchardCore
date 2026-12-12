using CrestApps.OrchardCore.Boards.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Boards.Core.Indexes;

/// <summary>
/// Maps boards to their index.
/// </summary>
public sealed class BoardIndexProvider : IndexProvider<Board>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BoardIndexProvider"/> class.
    /// </summary>
    public BoardIndexProvider()
    {
        CollectionName = BoardsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<Board> context)
        => context.For<BoardIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(board => new BoardIndex
            {
                ItemId = board.ItemId,
                Name = board.Name?.Length > 255 ? board.Name[..255] : board.Name,
                Source = board.Source,
                OwnerId = board.OwnerId,
                SharedWithTeamId = board.SharedWithTeamId,
                Order = board.Order,
                ModifiedUtc = board.ModifiedUtc ?? board.CreatedUtc,
            });
}
