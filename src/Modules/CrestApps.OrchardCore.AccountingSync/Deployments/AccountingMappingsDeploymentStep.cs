using System.Text.Json.Serialization;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Recipes;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AccountingSync.Deployments;

public sealed class AccountingMappingsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<AccountingMappingsDeploymentStep>("Accounting");
    private static readonly LocalizationSource _title = LocalizationSource.Create<AccountingMappingsDeploymentStep>("Accounting mappings");

    public override string Name => AccountingSyncConstants.RecipeSteps.Mappings;

    [JsonIgnore]
    public override LocalizationSource Category => _category;

    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

internal sealed class AccountingMappingsDeploymentSource : CatalogDeploymentSource<AccountingMappingsDeploymentStep, AccountingMapping>
{
    public AccountingMappingsDeploymentSource(IAccountingMappingManager manager)
        : base(AccountingMappingsRecipeStep.EntriesName, manager)
    {
    }
}

internal sealed class AccountingMappingsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(AccountingMappingsDeploymentStep);

    protected override string DisplayText => "Accounting mappings";

    protected override string Description => "Exports every accounting mapping of customers, items and tax codes.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
