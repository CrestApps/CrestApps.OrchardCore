using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Accounts.Recipes;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Accounts.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Lists.Indexes;
using OrchardCore.Localization;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Accounts.Deployments;

/// <summary>
/// Exports every account, with all of its parts, and optionally the records the accounts hold, as an <c>Accounts</c>
/// recipe step.
/// </summary>
public sealed class AccountsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<AccountsDeploymentStep>("Content");
    private static readonly LocalizationSource _title = LocalizationSource.Create<AccountsDeploymentStep>("Accounts");

    public override string Name => nameof(AccountsDeploymentStep);

    /// <summary>
    /// Gets or sets whether the records the accounts hold, such as their contacts and opportunities, are exported too.
    /// </summary>
    public bool IncludeRecords { get; set; } = true;

    [System.Text.Json.Serialization.JsonIgnore]
    public override LocalizationSource Category => _category;

    [System.Text.Json.Serialization.JsonIgnore]
    public override LocalizationSource Title => _title;
}

internal sealed class AccountsDeploymentSource : DeploymentSourceBase<AccountsDeploymentStep>
{
    private readonly ISession _session;
    private readonly IAccountContentTypeProvider _accountContentTypeProvider;

    public AccountsDeploymentSource(ISession session, IAccountContentTypeProvider accountContentTypeProvider)
    {
        _session = session;
        _accountContentTypeProvider = accountContentTypeProvider;
    }

    /// <summary>
    /// Gets how many accounts, or accounts' records, are read in one query.
    /// </summary>
    internal int BatchSize { get; init; } = 500;

    protected override async Task ProcessAsync(AccountsDeploymentStep step, DeploymentPlanResult result)
    {
        var accountTypes = (await _accountContentTypeProvider.GetAccountTypesAsync()).Select(type => type.Name).ToArray();
        var accounts = new JsonArray();
        var records = new JsonArray();
        var accountIds = new List<string>();

        // The accounts are read a page at a time, after the last document of the page before, so a site with many
        // accounts never loads them in one query.
        var lastDocumentId = 0L;

        while (accountTypes.Length > 0)
        {
            var after = lastDocumentId;
            var page = (await _session.Query<ContentItem, ContentItemIndex>(index => index.Latest && index.ContentType.IsIn(accountTypes) && index.DocumentId > after)
                .OrderBy(index => index.DocumentId)
                .Take(BatchSize)
                .ListAsync()).ToList();

            foreach (var account in page)
            {
                accounts.Add(JObject.FromObject(account));
                accountIds.Add(account.ContentItemId);
            }

            if (page.Count < BatchSize)
            {
                break;
            }

            lastDocumentId = page[^1].Id;
        }

        // The records an account holds sit in it through Orchard Core's list part.
        if (step.IncludeRecords)
        {
            foreach (var batch in accountIds.Chunk(BatchSize))
            {
                var items = await _session.Query<ContentItem, ContainedPartIndex>(index => index.ListContentItemId.IsIn(batch))
                    .With<ContentItemIndex>(index => index.Latest)
                    .ListAsync();

                foreach (var item in items)
                {
                    records.Add(JObject.FromObject(item));
                }
            }
        }

        var data = new JsonObject
        {
            ["name"] = AccountsStep.Name,
            ["Accounts"] = accounts,
        };

        if (step.IncludeRecords)
        {
            data["Records"] = records;
        }

        result.Steps.Add(data);
    }
}

internal sealed class AccountsDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, AccountsDeploymentStep>
{
    private static readonly LocalizationSource _exportSource = LocalizationSource.Create<AccountsDeploymentStepDisplayDriver>("Export");

    internal readonly IStringLocalizer S;

    public AccountsDeploymentStepDisplayDriver(IStringLocalizer<AccountsDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Display(AccountsDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("AccountsDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("AccountsDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(AccountsDeploymentStep step, BuildEditorContext context)
        => Initialize<AccountsDeploymentStepViewModel>("AccountsDeploymentStep_Fields_Edit", model => model.IncludeRecords = step.IncludeRecords)
            .Location(l => l.Zone("Content", "1").Card(_exportSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(AccountsDeploymentStep step, UpdateEditorContext context)
    {
        var model = new AccountsDeploymentStepViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix, value => value.IncludeRecords);

        step.IncludeRecords = model.IncludeRecords;

        return Edit(step, context);
    }
}
