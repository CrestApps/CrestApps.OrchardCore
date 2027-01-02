using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Tickets.Core.Indexes;

/// <summary>
/// Indexes a service desk settings record (a desk, status, priority, saved view or board) by id and name, in the
/// service desk's collection. Each kind of record has its own table, so each has its own index type.
/// </summary>
public abstract class TicketSettingsRecordIndex : CatalogItemIndex, INameAwareIndex
{
    /// <summary>
    /// The longest name the index keeps.
    /// </summary>
    public const int NameLength = 255;

    /// <summary>
    /// Gets or sets the record's name.
    /// </summary>
    public string Name { get; set; }
}
