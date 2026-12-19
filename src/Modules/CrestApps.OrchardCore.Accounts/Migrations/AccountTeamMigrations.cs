using CrestApps.OrchardCore.Accounts.Indexes;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Accounts.Migrations;

internal sealed class AccountTeamMigrations : DataMigration
{
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly ResumableSteps _steps;

    public AccountTeamMigrations(IContentDefinitionManager contentDefinitionManager, ResumableSteps steps)
    {
        _contentDefinitionManager = contentDefinitionManager;
        _steps = steps;
    }

    public async Task<int> CreateAsync()
    {
        await _contentDefinitionManager.AlterPartDefinitionAsync(AccountsConstants.ContentParts.Team, part => part
            .Attachable()
            .WithDisplayName("Account Team")
            .WithDescription("The staff who look after an account: its owner and the rest of the account team."));

        await AccountTypeParts.AttachAsync(_contentDefinitionManager, AccountsConstants.ContentParts.Team, "6");

        await CreateTeamIndexAsync();

        // Accounts made before the feature was enabled get their rows from the resumable step.
        await _steps.RequestAsync(AccountTeamReindexStep.StepName);

        return 3;
    }

    // PSA lane hardening-2: the account team index, so "my accounts" (plan 16.2) is found by staff id.
    public async Task<int> UpdateFrom1Async()
    {
        await CreateTeamIndexAsync();

        // The accounts saved before the index existed get their rows from the resumable step, a batch at a time.
        await _steps.RequestAsync(AccountTeamReindexStep.StepName);

        return 3;
    }

    // Version 2 filled the index in a deferred task, which doesn't run while a tenant starts, so the index of an upgraded
    // site may be empty: the resumable step fills it.
    public async Task<int> UpdateFrom2Async()
    {
        await _steps.RequestAsync(AccountTeamReindexStep.StepName);

        return 3;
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
}