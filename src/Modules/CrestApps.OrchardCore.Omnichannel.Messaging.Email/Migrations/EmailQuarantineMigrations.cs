using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Indexes;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Migrations;

/// <summary>
/// Creates the tables of the inbound quarantine and of the sender throttle's windows.
/// </summary>
internal sealed class EmailQuarantineMigrations : DataMigration
{
    private const string Collection = EmailChannelConstants.DeliverabilityCollectionName;

    /// <summary>
    /// The length of a sender window's identifier: the address's identifier, a colon and a 40-character hash.
    /// </summary>
    internal const int WindowIdLength = 80;

    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<EmailQuarantineIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("AddressId", column => column.WithLength(EmailDeliveryLogIndex.AddressIdLength))
            .Column<string>("Sender", column => column.WithLength(EmailDeliveryLogIndex.RecipientLength))
            .Column<string>("Subject", column => column.WithLength(EmailQuarantineIndex.SubjectLength))
            .Column<string>("Cause", column => column.WithLength(EmailQuarantineIndex.NameLength))
            .Column<int>("Status")
            .Column<DateTime>("QuarantinedUtc", column => column.NotNull()),
            collection: Collection);

        await SchemaBuilder.AlterIndexTableAsync<EmailQuarantineIndex>(table =>
        {
            table.CreateIndex("IDX_EmailQuarantine_ItemId", "ItemId", "DocumentId");

            // The list shows the newest first, narrowed by status, cause and address; pruning reads the oldest.
            table.CreateIndex("IDX_EmailQuarantine_Status", "Status", "QuarantinedUtc", "DocumentId");
            table.CreateIndex("IDX_EmailQuarantine_Cause", "Cause", "Status", "QuarantinedUtc");
            table.CreateIndex("IDX_EmailQuarantine_Address", "AddressId", "Status", "QuarantinedUtc");
            table.CreateIndex("IDX_EmailQuarantine_Sender", "Sender", "QuarantinedUtc");
        },
            collection: Collection);

        await SchemaBuilder.CreateMapIndexTableAsync<EmailInboundSenderWindowIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(WindowIdLength))
            .Column<DateTime>("LastReceivedUtc", column => column.NotNull()),
            collection: Collection);

        await SchemaBuilder.AlterIndexTableAsync<EmailInboundSenderWindowIndex>(table =>
        {
            table.CreateIndex("IDX_EmailInboundSenderWindow_ItemId", "ItemId", "DocumentId");
            table.CreateIndex("IDX_EmailInboundSenderWindow_Last", "LastReceivedUtc", "DocumentId");
        },
            collection: Collection);

        return 1;
    }
}
