using YesSql.Sql;

namespace CrestApps.OrchardCore.Tickets.Core.Indexes;

/// <summary>
/// Indexes the recurring ticket schedules: their name, whether they open tickets and when the next one is due, which the
/// background task scans.
/// </summary>
public sealed class RecurringTicketScheduleIndex : TicketSettingsRecordIndex
{
    /// <summary>
    /// Gets or sets whether the schedule opens tickets.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets when the next ticket is due, in UTC; <see langword="null"/> once the schedule has ended.
    /// </summary>
    public DateTime? NextRunUtc { get; set; }

    /// <summary>
    /// Creates the index table, in the service desk's collection.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task that completes when the table exists.</returns>
    public static async Task CreateTableAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<RecurringTicketScheduleIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Name", column => column.Nullable().WithLength(NameLength))
            .Column<bool>("Enabled")
            .Column<DateTime>("NextRunUtc", column => column.Nullable()),
            collection: TicketsConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<RecurringTicketScheduleIndex>(table => table
            .CreateIndex("IDX_RecurringTicketSchedule_ItemId", "ItemId", "DocumentId"),
            collection: TicketsConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<RecurringTicketScheduleIndex>(table => table
            .CreateIndex("IDX_RecurringTicketSchedule_Due", "Enabled", "NextRunUtc", "DocumentId"),
            collection: TicketsConstants.CollectionName);
    }
}
