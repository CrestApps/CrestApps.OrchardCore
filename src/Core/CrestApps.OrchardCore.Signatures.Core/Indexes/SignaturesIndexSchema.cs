using YesSql.Sql;

namespace CrestApps.OrchardCore.Signatures.Core.Indexes;

/// <summary>
/// Creates the signature index tables.
/// </summary>
public static class SignaturesIndexSchema
{
    internal const int TextLength = 255;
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

        const string collection = SignaturesConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<SignatureRequestIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("OwnerKind", column => column.Nullable().WithLength(KindLength))
            .Column<string>("OwnerId", column => column.Nullable().WithLength(IdLength))
            .Column<int>("Status")
            .Column<string>("DocumentTitle", column => column.Nullable().WithLength(TextLength))
            .Column<string>("SignerName", column => column.Nullable().WithLength(TextLength))
            .Column<string>("SignerEmail", column => column.Nullable().WithLength(TextLength))
            .Column<string>("SignerUserId", column => column.Nullable().WithLength(IdLength))
            .Column<DateTime>("CreatedUtc")
            .Column<DateTime>("ExpiresUtc"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<SignatureRequestIndex>(table =>
        {
            table.CreateIndex("IDX_SignatureRequestIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_SignatureRequestIndex_Owner", "OwnerKind", "OwnerId", "CreatedUtc");
            table.CreateIndex("IDX_SignatureRequestIndex_Status", "Status", "ExpiresUtc", "CreatedUtc");
            table.CreateIndex("IDX_SignatureRequestIndex_Created", "CreatedUtc");
            table.CreateIndex("IDX_SignatureRequestIndex_SignerEmail", "SignerEmail");
            table.CreateIndex("IDX_SignatureRequestIndex_SignerUserId", "SignerUserId");
        }, collection: collection);

        await AddSignerPartyAsync(schemaBuilder);
    }

    /// <summary>
    /// Adds the party the person signs as or for to the index, on a site that created it without. A request kept before
    /// is found by its party once it is saved again.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    public static async Task AddSignerPartyAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.AlterIndexTableAsync<SignatureRequestIndex>(table =>
        {
            table.AddColumn<string>("SignerPartyKind", column => column.Nullable().WithLength(KindLength));
            table.AddColumn<string>("SignerPartyId", column => column.Nullable().WithLength(IdLength));
        }, collection: SignaturesConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<SignatureRequestIndex>(table =>
            table.CreateIndex("IDX_SignatureRequestIndex_SignerParty", "SignerPartyKind", "SignerPartyId"), collection: SignaturesConstants.CollectionName);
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
