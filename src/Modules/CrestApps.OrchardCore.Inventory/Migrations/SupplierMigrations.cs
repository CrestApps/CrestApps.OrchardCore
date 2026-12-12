using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Inventory.Migrations;

/// <summary>
/// Defines the supplier part, adds it to the Account type the Accounts feature creates, and creates the supplier index.
/// </summary>
internal sealed class SupplierMigrations : DataMigration
{
    private readonly IContentDefinitionManager _contentDefinitionManager;

    public SupplierMigrations(IContentDefinitionManager contentDefinitionManager)
    {
        _contentDefinitionManager = contentDefinitionManager;
    }

    public async Task<int> CreateAsync()
    {
        await _contentDefinitionManager.AlterPartDefinitionAsync(nameof(SupplierPart), part => part
            .Attachable()
            .WithDisplayName("Supplier")
            .WithDescription("Makes an account a supplier that purchase orders and requisitions buy stock from."));

        // Another account type can be given the part by hand.
        if (await _contentDefinitionManager.GetTypeDefinitionAsync(AccountsConstants.ContentTypes.Account) is { } accountType &&
            !accountType.Parts.Any(part => part.PartDefinition?.Name == nameof(SupplierPart)))
        {
            await _contentDefinitionManager.AlterTypeDefinitionAsync(AccountsConstants.ContentTypes.Account, type => type
                .WithPart(nameof(SupplierPart), part => part.WithPosition("20")));
        }

        await SchemaBuilder.CreateMapIndexTableAsync<SupplierIndex>(table => table
            .Column<string>("AccountContentItemId", column => column.WithLength(26))
            .Column<string>("Name", column => column.Nullable().WithLength(SupplierIndexProvider.NameLength))
            .Column<string>("SupplierCode", column => column.Nullable().WithLength(SupplierIndexProvider.CodeLength)));

        await SchemaBuilder.AlterIndexTableAsync<SupplierIndex>(table =>
        {
            table.CreateIndex("IDX_SupplierIndex_Account", "DocumentId", "AccountContentItemId");
            table.CreateIndex("IDX_SupplierIndex_Name", "DocumentId", "Name");
        });

        return 1;
    }
}
