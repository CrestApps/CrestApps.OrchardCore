using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Suggestions.Portability;

/// <summary>
/// The entry name of the <c>AISuggestions</c> recipe step.
/// </summary>
internal static class AISuggestionsRecipeEntries
{
    public const string Suggestions = "Suggestions";
}

/// <summary>
/// Creates or updates AI suggestions with their decisions, matched by <c>ItemId</c>, to move the history of what was
/// suggested, accepted and rejected between sites.
/// </summary>
internal sealed class AISuggestionsRecipeStep : CatalogRecipeStep<AISuggestion>
{
    public AISuggestionsRecipeStep(ICatalogManager<AISuggestion> manager)
        : base(AISuggestionsConstants.RecipeStepName, AISuggestionsRecipeEntries.Suggestions, manager)
    {
    }
}

/// <summary>The schema of the <c>AISuggestions</c> recipe step.</summary>
internal sealed class AISuggestionsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => AISuggestionsConstants.RecipeStepName;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (AISuggestionsRecipeEntries.Suggestions, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The id; omit it to create one.")),
                            ("Kind", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The kind, such as TicketTriage.")),
                            ("Subject", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The record it is about, as Kind:Id.")),
                            ("UserId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The user it was written for.")),
                            ("Status", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Pending", "Accepted", "Rejected", "AutoApplied", "Undone").Description("Where it stands.")),
                            ("Confidence", new JsonSchemaBuilder().Type(SchemaValueType.Number | SchemaValueType.Null).Description("How sure the model was, from 0 to 1.")),
                            ("Model", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The model that answered.")),
                            ("TemplateId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The prompt template.")),
                            ("Text", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("What the model answered.")),
                            ("Result", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("The suggestion as its kind read it.")),
                            ("Note", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("A note on the decision.")))
                        .AdditionalProperties(true))
                    .Description("The AI suggestions to create or update by id.")),
            ],
            [AISuggestionsRecipeEntries.Suggestions]);
}

/// <summary>Exports every AI suggestion.</summary>
public sealed class AISuggestionsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<AISuggestionsDeploymentStep>("Artificial intelligence");
    private static readonly LocalizationSource _title = LocalizationSource.Create<AISuggestionsDeploymentStep>("AI suggestions");

    /// <inheritdoc/>
    public override string Name => AISuggestionsConstants.RecipeStepName;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

internal sealed class AISuggestionsDeploymentSource : CatalogDeploymentSource<AISuggestionsDeploymentStep, AISuggestion>
{
    public AISuggestionsDeploymentSource(ICatalogManager<AISuggestion> manager)
        : base(AISuggestionsRecipeEntries.Suggestions, manager)
    {
    }
}

internal sealed class AISuggestionsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(AISuggestionsDeploymentStep);

    protected override string DisplayText => "AI suggestions";

    protected override string Description => "Exports every AI suggestion with its decision.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
