using CrestApps.OrchardCore.Boards.Core.Indexes;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Boards.Core.Services;

/// <summary>
/// Stores boards.
/// </summary>
public sealed class BoardStore : DocumentCatalog<Board, BoardIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BoardStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public BoardStore(ISession session)
        : base(session)
    {
        CollectionName = BoardsConstants.CollectionName;
    }
}
