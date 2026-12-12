using YesSql.Sql;

namespace CrestApps.OrchardCore.Waivers.Core.Indexes;

/// <summary>
/// Creates the waiver index tables.
/// </summary>
public static class WaiversIndexSchema
{
    internal const int NameLength = 255;
    internal const int IdLength = 64;
    internal const int KindLength = 50;

    /// <summary>
    /// Creates the tables and their indexes.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task that completes when the tables exist.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = WaiversConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<WaiverDocumentIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Name", column => column.Nullable().WithLength(NameLength))
            .Column<bool>("IsActive", column => column.WithDefault(true)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<WaiverDocumentIndex>(table =>
        {
            table.CreateIndex("IDX_WaiverDocumentIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_WaiverDocumentIndex_Active", "IsActive", "Name");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<WaiverSignatureIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("WaiverId", column => column.Nullable().WithLength(26))
            .Column<string>("PartyKind", column => column.Nullable().WithLength(KindLength))
            .Column<string>("PartyId", column => column.Nullable().WithLength(IdLength))
            .Column<string>("SignedForName", column => column.Nullable().WithLength(NameLength))
            .Column<string>("SignerUserId", column => column.Nullable().WithLength(IdLength))
            .Column<string>("SignerName", column => column.Nullable().WithLength(NameLength))
            .Column<int>("VersionNumber")
            .Column<DateTime>("SignedUtc")
            .Column<bool>("IsWithdrawn", column => column.WithDefault(false)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<WaiverSignatureIndex>(table =>
        {
            table.CreateIndex("IDX_WaiverSignatureIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_WaiverSignatureIndex_Party", "PartyKind", "PartyId", "WaiverId", "IsWithdrawn");
            table.CreateIndex("IDX_WaiverSignatureIndex_Waiver", "WaiverId", "SignedUtc");
            table.CreateIndex("IDX_WaiverSignatureIndex_Signer", "SignerUserId", "PartyKind");
        }, collection: collection);
    }

    /// <summary>
    /// Cuts a value to the length of its column.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="length">The column's length.</param>
    /// <returns>The value, cut when it is longer.</returns>
    internal static string Fit(string value, int length)
        => value?.Length > length ? value[..length] : value;
}
