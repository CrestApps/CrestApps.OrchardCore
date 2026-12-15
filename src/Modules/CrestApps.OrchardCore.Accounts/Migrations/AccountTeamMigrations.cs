using CrestApps.OrchardCore.Accounts.Indexes;
using CrestApps.OrchardCore.Accounts.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell.Scope;
using YesSql;
using YesSql.Services;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Accounts.Migrations;

internal sealed class AccountTeamMigrations : DataMigration
{
    private const int ReindexBatchSize = 100;

    private readonly IContentDefinitionManager _contentDefinitionManager;

    public AccountTeamMigrations(IContentDefinitionManager contentDefinitionManager)
    {
        _contentDefinitionManager = contentDefinitionManager;
    }

    public async Task<int> CreateAsync()
    {
        await _contentDefinitionManager.AlterPartDefinitionAsync(AccountsConstants.ContentParts.Team, part => part
            .Attachable()
            .WithDisplayName("Account Team")
            .WithDescription("The staff who look after an account: its owner and the rest of the account team."));

        await AccountTypeParts.AttachAsync(_contentDefinitionManager, AccountsConstants.ContentParts.Team, "6");

        await CreateTeamIndexAsync();

        return 2;
    }

    // PSA lane hardening-2: the account team index, so "my accounts" (plan 16.2) is found by staff id.
    public async Task<int> UpdateFrom1Async()
    {
        await CreateTeamIndexAsync();

        // The accounts saved before the index existed get their rows once the tenant has started.
        ShellScope.AddDeferredTask(ReindexAccountsAsync);

        return 2;
    }

    private async Task CreateTeamIndexAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<AccountTeamIndex>(table => table
            .Column<string>("AccountContentItemId", column => column.WithLength(26))
            .Column<string>("StaffMemberId", column => column.WithLength(26))
            .Column<bool>("Owner")
            .Column<bool>("Published")
            .Column<bool>("Latest"));

        await SchemaBuilder.AlterIndexTableAsync<AccountTeamIndex>(table => table
            .CreateIndex("IDX_AccountTeamIndex_StaffMemberId", "StaffMemberId", "Published", "Latest"));
    }

    private static async Task ReindexAccountsAsync(ShellScope scope)
    {
        var contentDefinitionManager = scope.ServiceProvider.GetRequiredService<IContentDefinitionManager>();
        var store = scope.ServiceProvider.GetRequiredService<IStore>();
        var contentTypes = (await contentDefinitionManager.ListTypeDefinitionsAsync())
            .Where(type => type.Parts.Any(part => string.Equals(part.PartDefinition.Name, AccountsConstants.ContentParts.Team, StringComparison.Ordinal)))
            .Select(type => type.Name)
            .ToArray();

        if (contentTypes.Length == 0)
        {
            return;
        }

        var documentId = 0L;
        var reindexed = 0;

        while (true)
        {
            await using var session = store.CreateSession();

            var batch = await session.Query<ContentItem, ContentItemIndex>(index =>
                (index.Published || index.Latest) && index.ContentType.IsIn(contentTypes) && index.DocumentId > documentId)
                .OrderBy(index => index.DocumentId)
                .Take(ReindexBatchSize)
                .ListAsync();

            if (batch.Count == 0)
            {
                break;
            }

            foreach (var contentItem in batch)
            {
                documentId = Math.Max(documentId, contentItem.Id);

                if (contentItem.Has<AccountTeamPart>())
                {
                    await session.SaveAsync(contentItem);
                    reindexed++;
                }
            }

            await session.SaveChangesAsync();
        }

        var logger = scope.ServiceProvider.GetRequiredService<ILogger<AccountTeamMigrations>>();

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Indexed the account teams of {Count} account version(s).", reindexed);
        }
    }
}
