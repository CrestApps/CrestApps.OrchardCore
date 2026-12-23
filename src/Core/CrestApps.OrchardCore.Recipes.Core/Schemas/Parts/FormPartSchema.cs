using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;

/// <summary>
/// Schema definition for the FormPart, which renders a form.
/// </summary>
public sealed class FormPartSchema : PartSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "FormPart";

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => RecipeStepSchemaBuilders.Object(
        [
            ("Action", RecipeStepSchemaBuilders.String().Description("The URL the form is posted to. Leave it empty when WorkflowTypeId is set.")),
            ("Method", RecipeStepSchemaBuilders.String().Examples("POST", "GET").Description("The HTTP method of the form.")),
            ("WorkflowTypeId", RecipeStepSchemaBuilders.String().Description("The identifier of the workflow type that handles the form.")),
            ("EncType", RecipeStepSchemaBuilders.String().Examples("application/x-www-form-urlencoded", "multipart/form-data", "text/plain").Description("The encoding type of the form.")),
            ("EnableAntiForgeryToken", RecipeStepSchemaBuilders.Boolean().Default(true).Description("Whether the form includes an antiforgery token.")),
            ("SaveFormLocation", RecipeStepSchemaBuilders.Boolean().Default(true).Description("Whether the URL of the page is saved, so the 'HttpRedirectToFormLocationTask' workflow activity can return to it.")),
        ]);
}
