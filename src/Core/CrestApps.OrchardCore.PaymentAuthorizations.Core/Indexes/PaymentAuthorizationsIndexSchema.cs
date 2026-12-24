using YesSql.Sql;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Indexes;

/// <summary>
/// Creates the index tables of Payment Authorizations. The lengths keep every database index within SQL Server's limits.
/// </summary>
public static class PaymentAuthorizationsIndexSchema
{
    internal const int TextLength = 255;
    internal const int IdLength = 64;
    internal const int KindLength = 50;
    internal const int Last4Length = 4;

    /// <summary>
    /// Creates the tables and their indexes.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task that ends when the tables exist.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = PaymentAuthorizationsConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<PaymentAuthorizationIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("PayerKind", column => column.Nullable().WithLength(KindLength))
            .Column<string>("PayerId", column => column.Nullable().WithLength(IdLength))
            .Column<string>("PayerName", column => column.Nullable().WithLength(TextLength))
            .Column<string>("Rail", column => column.Nullable().WithLength(KindLength))
            .Column<string>("Last4", column => column.Nullable().WithLength(Last4Length))
            .Column<string>("SignerName", column => column.Nullable().WithLength(TextLength))
            .Column<string>("SignerEmail", column => column.Nullable().WithLength(TextLength))
            .Column<string>("SignerUserId", column => column.Nullable().WithLength(IdLength))
            .Column<int>("Status")
            .Column<int>("EndDay")
            .Column<DateTime>("RetainUntilUtc")
            .Column<DateTime>("CreatedUtc"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<PaymentAuthorizationIndex>(table =>
        {
            table.CreateIndex("IDX_PaymentAuthorizationIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_PaymentAuthorizationIndex_Payer", "PayerKind", "PayerId", "CreatedUtc");
            table.CreateIndex("IDX_PaymentAuthorizationIndex_StatusEnd", "Status", "EndDay");
            table.CreateIndex("IDX_PaymentAuthorizationIndex_StatusCreated", "Status", "CreatedUtc");
            table.CreateIndex("IDX_PaymentAuthorizationIndex_Created", "CreatedUtc");
            table.CreateIndex("IDX_PaymentAuthorizationIndex_RetainUntil", "RetainUntilUtc");
            table.CreateIndex("IDX_PaymentAuthorizationIndex_SignerEmail", "SignerEmail");
            table.CreateIndex("IDX_PaymentAuthorizationIndex_SignerUserId", "SignerUserId");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<PaymentAuthorizationUseIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("AuthorizationId", column => column.WithLength(26))
            .Column<string>("ChargeKey", column => column.WithLength(PaymentAuthorizationsConstants.MaxChargeKeyLength))
            .Column<int>("Day"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<PaymentAuthorizationUseIndex>(table =>
        {
            table.CreateIndex("IDX_PaymentAuthorizationUseIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_PaymentAuthorizationUseIndex_Day", "AuthorizationId", "Day");
            table.CreateIndex("IDX_PaymentAuthorizationUseIndex_ChargeKey", "ChargeKey");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<PaymentAuthorizationAuditIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("AuthorizationId", column => column.WithLength(26))
            .Column<DateTime>("DeletedUtc"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<PaymentAuthorizationAuditIndex>(table =>
        {
            table.CreateIndex("IDX_PaymentAuthorizationAuditIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_PaymentAuthorizationAuditIndex_AuthorizationId", "AuthorizationId");
        }, collection: collection);
    }

    internal static string Fit(string value, int length)
        => value?.Length > length ? value[..length] : value;
}
