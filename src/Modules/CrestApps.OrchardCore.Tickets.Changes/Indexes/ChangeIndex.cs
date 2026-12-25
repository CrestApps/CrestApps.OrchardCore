using CrestApps.OrchardCore.Tickets.Models;
using OrchardCore.ContentManagement;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tickets.Changes.Indexes;

/// <summary>
/// One row per change, the latest version of a ticket with a <see cref="ChangePart"/>: the change list, the standard
/// change templates, the change calendar and the overlap check read it. Kept beside the ticket index, which stays as
/// Tickets defines it.
/// </summary>
public sealed class ChangeIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the ticket's content item id.
    /// </summary>
    public string ContentItemId { get; set; }

    /// <summary>
    /// Gets or sets the ticket's desk.
    /// </summary>
    public string DeskId { get; set; }

    /// <summary>
    /// Gets or sets the ticket number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the change's type.
    /// </summary>
    public string ChangeType { get; set; }

    /// <summary>
    /// Gets or sets the change's state.
    /// </summary>
    public string State { get; set; }

    /// <summary>
    /// Gets or sets the change's risk.
    /// </summary>
    public string Risk { get; set; }

    /// <summary>
    /// Gets or sets when it is planned to start, in UTC.
    /// </summary>
    public DateTime? PlannedStartUtc { get; set; }

    /// <summary>
    /// Gets or sets when it is planned to end, in UTC.
    /// </summary>
    public DateTime? PlannedEndUtc { get; set; }

    /// <summary>
    /// Gets or sets whether it is a standard change template.
    /// </summary>
    public bool IsTemplate { get; set; }
}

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

/// <summary>
/// Creates the change index table.
/// </summary>
public static class ChangeIndexSchema
{
    /// <summary>
    /// Creates the table and its indexes.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<ChangeIndex>(table => table
            .Column<string>("ContentItemId", column => column.WithLength(26))
            .Column<string>("DeskId", column => column.Nullable().WithLength(26))
            .Column<string>("Number", column => column.Nullable().WithLength(64))
            .Column<string>("ChangeType", column => column.Nullable().WithLength(20))
            .Column<string>("State", column => column.Nullable().WithLength(20))
            .Column<string>("Risk", column => column.Nullable().WithLength(20))
            .Column<DateTime>("PlannedStartUtc", column => column.Nullable())
            .Column<DateTime>("PlannedEndUtc", column => column.Nullable())
            .Column<bool>("IsTemplate", column => column.WithDefault(false)));

        await schemaBuilder.AlterIndexTableAsync<ChangeIndex>(table =>
        {
            table.CreateIndex("IDX_ChangeIndex_ContentItemId", "ContentItemId", "DocumentId");
            table.CreateIndex("IDX_ChangeIndex_State", "IsTemplate", "State", "DeskId", "DocumentId");
            table.CreateIndex("IDX_ChangeIndex_Window", "PlannedStartUtc", "PlannedEndUtc", "DocumentId");
        });
    }
}
