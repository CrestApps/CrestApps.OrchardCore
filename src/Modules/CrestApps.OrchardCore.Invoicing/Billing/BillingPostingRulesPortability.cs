using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Creates or updates billing posting rules, matched by <c>ItemId</c>, else by <c>Name</c>.
/// </summary>
internal sealed class BillingPostingRulesRecipeStep : CatalogRecipeStep<BillingPostingRule>
{
    public const string EntriesName = "Rules";

    private readonly IBillingPostingRuleStore _store;

    public BillingPostingRulesRecipeStep(ICatalogManager<BillingPostingRule> manager, IBillingPostingRuleStore store)
        : base(InvoicingConstants.BillingReview.PostingRulesStep, EntriesName, manager)
    {
        _store = store;
    }

    protected override async ValueTask<BillingPostingRule> FindExistingAsync(string id, JsonObject data)
    {
        if (!string.IsNullOrEmpty(id) && await Manager.FindByIdAsync(id) is { } rule)
        {
            return rule;
        }

        return data[nameof(BillingPostingRule.Name)] is JsonValue value && value.TryGetValue<string>(out var name)
            ? await _store.FindByNameAsync(name)
            : null;
    }
}

/// <summary>
/// The schema of the <c>BillingPostingRules</c> recipe step.
/// </summary>
internal sealed class BillingPostingRulesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => InvoicingConstants.BillingReview.PostingRulesStep;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (BillingPostingRulesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The rule id; omit it to match by name or create one.")),
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                            ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("What the rule is for.")),
                            ("SourceType", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The source whose waiting items it approves, such as Agreement, TimeEntry, Expense or Manual.")),
                            ("MaximumAmount", new JsonSchemaBuilder().Type(SchemaValueType.Number | SchemaValueType.Null).Description("The largest amount of an item it approves; null for no limit.")),
                            ("PostImmediately", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the items it approves are posted at once.")),
                            ("Enabled", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the rule runs.")))
                        .Required("Name", "SourceType")
                        .AdditionalProperties(true))
                    .Description("The billing posting rules to create or update by id or name.")),
            ],
            [BillingPostingRulesRecipeStep.EntriesName]);
}

/// <summary>
/// Exports every billing posting rule.
/// </summary>
public sealed class BillingPostingRulesDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<BillingPostingRulesDeploymentStep>("Invoicing");
    private static readonly LocalizationSource _title = LocalizationSource.Create<BillingPostingRulesDeploymentStep>("Billing posting rules");

    /// <inheritdoc/>
    public override string Name => InvoicingConstants.BillingReview.PostingRulesStep;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Writes every billing posting rule into a deployment plan's recipe.
/// </summary>
internal sealed class BillingPostingRulesDeploymentSource : CatalogDeploymentSource<BillingPostingRulesDeploymentStep, BillingPostingRule>
{
    public BillingPostingRulesDeploymentSource(ICatalogManager<BillingPostingRule> manager)
        : base(BillingPostingRulesRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// Describes the billing posting rules deployment step.
/// </summary>
internal sealed class BillingPostingRulesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(BillingPostingRulesDeploymentStep);

    protected override string DisplayText => "Billing posting rules";

    protected override string Description => "Exports every billing posting rule.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
