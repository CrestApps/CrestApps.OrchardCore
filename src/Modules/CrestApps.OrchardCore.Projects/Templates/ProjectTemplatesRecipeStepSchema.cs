using CrestApps.OrchardCore.Projects.Recipes;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Projects.Templates;

/// <summary>
/// The schema of the <c>ProjectTemplates</c> recipe step.
/// </summary>
internal sealed class ProjectTemplatesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => ProjectsConstants.RecipeSteps.ProjectTemplates;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (ProjectTemplatesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The template id; omit it to match by name or create one.")),
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                            ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("What projects made from it deliver.")),
                            ("TypeId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The project type of the projects made from it.")),
                            ("BillingMethod", ProjectsRecipeSchemas.Status("How projects made from it are billed.", "TimeAndMaterials", "FixedPrice", "Retainer", "NonBillable")),
                            ("Phases", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(ProjectsRecipeSchemas.Phase()).MaxItems(ProjectsConstants.MaxPhases).Description("The phases.")),
                            ("Tasks", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder()
                                .Type(SchemaValueType.Object)
                                .Properties(
                                    ("Id", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The task's id in the template; dependencies name it.")),
                                    ("PhaseId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The phase, by its id in the template.")),
                                    ("Title", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The title.")),
                                    ("WorkRoleId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The work role the task needs; templates name roles, never people.")),
                                    ("DurationMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description("The working minutes it takes; 0 is a milestone.")),
                                    ("EstimateMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description("The effort, in minutes.")),
                                    ("BillingTrigger", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the milestone bills its agreement milestone once achieved.")),
                                    ("Dependencies", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(ProjectsRecipeSchemas.Dependency()).Description("The template tasks it depends on.")))
                                .Required("Title")
                                .AdditionalProperties(true)).Description("The tasks.")),
                            ("BudgetLines", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(ProjectsRecipeSchemas.BudgetLine()).Description("The budget.")),
                            ("Active", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the template can be chosen.")))
                        .Required("Name")
                        .AdditionalProperties(true))
                    .Description("The project templates to create or update by id or name.")),
            ],
            [ProjectTemplatesRecipeStep.EntriesName]);
}
