using CrestApps.OrchardCore.Memberships.Indexes;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Data.Migration;
using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Memberships.Migrations;

/// <summary>
/// Creates the indexes of memberships, the people they cover and check-ins, and the attachable Membership part.
/// </summary>
internal sealed class MembershipMigrations : DataMigration
{
    /// <summary>
    /// The assembly memberships were stored from before they moved to Memberships.Abstractions.
    /// </summary>
    internal const string LegacyAssemblyName = "CrestApps.OrchardCore.Memberships";

    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IStore _store;

    public MembershipMigrations(IContentDefinitionManager contentDefinitionManager, IStore store)
    {
        _contentDefinitionManager = contentDefinitionManager;
        _store = store;
    }

    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<MembershipIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("UserId", column => column.WithLength(26))
            .Column<string>("ContentItemId", column => column.WithLength(26))
            .Column<string>("UserName", column => column.Nullable().WithLength(255))
            .Column<int>("Status")
            .Column<DateTime>("EndsUtc", column => column.Nullable())
            .Column<DateTime>("CreatedUtc")
            .Column<DateTime>("RemindAfterUtc", column => column.Nullable()),
            collection: MembershipsConstants.CollectionName
        );

        await SchemaBuilder.AlterIndexTableAsync<MembershipIndex>(table =>
        {
            table.CreateIndex("IDX_MembershipIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_MembershipIndex_User", "UserId");
            table.CreateIndex("IDX_MembershipIndex_Ends", "Status", "EndsUtc");
            table.CreateIndex("IDX_MembershipIndex_Remind", "Status", "RemindAfterUtc");
        }, collection: MembershipsConstants.CollectionName);

        await CreatePeopleAndVisitsAsync();

        await _contentDefinitionManager.AlterPartDefinitionAsync(nameof(MembershipPart), part => part
            .Attachable()
            .WithDisplayName("Membership")
            .WithDescription("Makes a product a membership: buying it puts the buyer in roles for its length.")
        );

        return 2;
    }

    /// <summary>
    /// Memberships moved to Memberships.Abstractions, and gained the people they cover, cards, visits and renewal
    /// reminders.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom1Async()
    {
        await DocumentTypeAssemblyMove.MoveAsync(SchemaBuilder, _store, MembershipsConstants.CollectionName, LegacyAssemblyName, typeof(Membership));

        await SchemaBuilder.AlterIndexTableAsync<MembershipIndex>(table => table
            .AddColumn<DateTime>("RemindAfterUtc", column => column.Nullable()),
            collection: MembershipsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<MembershipIndex>(table => table
            .CreateIndex("IDX_MembershipIndex_Remind", "Status", "RemindAfterUtc"),
            collection: MembershipsConstants.CollectionName);

        await CreatePeopleAndVisitsAsync();

        return 2;
    }

    private async Task CreatePeopleAndVisitsAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<MembershipPersonIndex>(table => table
            .Column<string>("MembershipId", column => column.WithLength(26))
            .Column<string>("MemberId", column => column.Nullable().WithLength(26))
            .Column<string>("CardNumber", column => column.Nullable().WithLength(MembershipsConstants.CardNumberLength))
            .Column<string>("UserId", column => column.Nullable().WithLength(26)),
            collection: MembershipsConstants.CollectionName
        );

        await SchemaBuilder.AlterIndexTableAsync<MembershipPersonIndex>(table =>
        {
            table.CreateIndex("IDX_MembershipPersonIndex_Card", "CardNumber");
            table.CreateIndex("IDX_MembershipPersonIndex_User", "UserId");
        }, collection: MembershipsConstants.CollectionName);

        await SchemaBuilder.CreateMapIndexTableAsync<MembershipVisitIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("MembershipId", column => column.WithLength(26))
            .Column<string>("CardNumber", column => column.Nullable().WithLength(MembershipsConstants.CardNumberLength))
            .Column<DateTime>("CheckedInUtc"),
            collection: MembershipsConstants.VisitsCollectionName
        );

        await SchemaBuilder.AlterIndexTableAsync<MembershipVisitIndex>(table =>
        {
            table.CreateIndex("IDX_MembershipVisitIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_MembershipVisitIndex_Membership", "MembershipId", "CheckedInUtc");
            table.CreateIndex("IDX_MembershipVisitIndex_Card", "CardNumber", "CheckedInUtc");
        }, collection: MembershipsConstants.VisitsCollectionName);
    }
}
