using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Email.Indexes;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tickets.Email.Migrations;

/// <summary>
/// Creates the tables of the e-mail address mappings and of the tickets' e-mail threads, in the service desk's collection.
/// </summary>
internal sealed class TicketEmailMigrations : DataMigration
{
    private const string Collection = TicketsConstants.CollectionName;

    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<TicketEmailAddressIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Name", column => column.Nullable().WithLength(TicketSettingsRecordIndex.NameLength)),
            collection: Collection);

        await SchemaBuilder.AlterIndexTableAsync<TicketEmailAddressIndex>(table => table
            .CreateIndex("IDX_TicketEmailAddress_ItemId", "ItemId", "DocumentId"),
            collection: Collection);

        await SchemaBuilder.CreateMapIndexTableAsync<TicketEmailThreadIndex>(table => table
            .Column<string>("TicketId", column => column.WithLength(26)),
            collection: Collection);

        await SchemaBuilder.AlterIndexTableAsync<TicketEmailThreadIndex>(table => table
            .CreateIndex("IDX_TicketEmailThread_Ticket", "TicketId", "DocumentId"),
            collection: Collection);

        await SchemaBuilder.CreateMapIndexTableAsync<TicketEmailMessageIndex>(table => table
            .Column<string>("MessageId", column => column.WithLength(TicketEmailMessageIndex.MessageIdLength))
            .Column<string>("TicketId", column => column.WithLength(26)),
            collection: Collection);

        await SchemaBuilder.AlterIndexTableAsync<TicketEmailMessageIndex>(table =>
        {
            table.CreateIndex("IDX_TicketEmailMessage_MessageId", "MessageId", "DocumentId");
            table.CreateIndex("IDX_TicketEmailMessage_Ticket", "TicketId", "DocumentId");
        },
            collection: Collection);

        return 1;
    }
}
