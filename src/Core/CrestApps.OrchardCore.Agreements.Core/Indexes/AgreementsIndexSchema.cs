using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Agreements.Core.Indexes;

/// <summary>
/// Creates the agreements' index tables: <see cref="CreateAsync"/> the latest shape for a new tenant, the other methods
/// one release's additions each, for a tenant that has the earlier shape.
/// </summary>
public static class AgreementsIndexSchema
{
    /// <summary>
    /// Creates every index table of agreements in its latest shape.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await CreateAgreementIndexAsync(schemaBuilder);
        await AddKindAndTypeAsync(schemaBuilder);
        await AgreementCoverageIndexSchema.CreateAsync(schemaBuilder);
        await AddVersionsAndAmendmentsAsync(schemaBuilder);
    }

    /// <summary>
    /// Adds the version, the earlier version and whether its periods are settled to the agreement index, and the
    /// amendment index and the index of the notices to its observers.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task AddVersionsAndAmendmentsAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = AgreementsConstants.CollectionName;

        await schemaBuilder.AlterIndexTableAsync<AgreementIndex>(table =>
        {
            table.AddColumn<int>("VersionNumber", column => column.Nullable());
            table.AddColumn<bool>("PeriodsSettled", column => column.NotNull().WithDefault(false));
            table.AddColumn<string>("ParentAgreementId", column => column.Nullable().WithLength(26));
        }, collection: collection);

        await schemaBuilder.AlterIndexTableAsync<AgreementIndex>(table => table.CreateIndex("IDX_AgreementIndex_Parent", "ParentAgreementId"), collection: collection);

        await AgreementAmendmentIndexSchema.CreateAsync(schemaBuilder);
        await LeasedWorkItemIndexSchema.CreateAsync(schemaBuilder, collection);
    }

    /// <summary>
    /// Creates the agreement index table as it was first released.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAgreementIndexAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = AgreementsConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<AgreementIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Number", column => column.Nullable().WithLength(32))
            .Column<string>("Name", column => column.Nullable().WithLength(255))
            .Column<string>("Status", column => column.Nullable().WithLength(20))
            .Column<string>("AccountId", column => column.Nullable().WithLength(64)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<AgreementIndex>(table =>
        {
            table.CreateIndex("IDX_AgreementIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_AgreementIndex_Status", "Status", "Number");
            table.CreateIndex("IDX_AgreementIndex_Account", "AccountId", "Status");
        }, collection: collection);
    }

    /// <summary>
    /// Adds the agreement kind and type to the agreement index, and the agreement type index (WP06-T04).
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task AddKindAndTypeAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = AgreementsConstants.CollectionName;

        await schemaBuilder.AlterIndexTableAsync<AgreementIndex>(table =>
        {
            table.AddColumn<string>("Kind", column => column.Nullable().WithLength(64));
            table.AddColumn<string>("TypeId", column => column.Nullable().WithLength(26));
        }, collection: collection);

        await schemaBuilder.AlterIndexTableAsync<AgreementIndex>(table =>
        {
            table.CreateIndex("IDX_AgreementIndex_Kind", "Kind", "Status");
            table.CreateIndex("IDX_AgreementIndex_Type", "TypeId");
        }, collection: collection);

        await AgreementTypeIndexSchema.CreateAsync(schemaBuilder);
    }
}
