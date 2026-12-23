using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.Surveys.Core.Schemas;
using CrestApps.OrchardCore.Surveys.Models;
using Json.Schema;

namespace CrestApps.OrchardCore.Surveys.Recipes;

/// <summary>
/// Describes the SurveyInvitations recipe step.
/// </summary>
internal sealed class SurveyInvitationsRecipeStepSchema : RecipeStepSchemaBase
{
    /// <inheritdoc />
    public override string Name => SurveysRecipeSteps.Invitations;

    /// <inheritdoc />
    protected override JsonSchema CreateSchema()
    {
        var invitation = SurveyModelSchemaBuilder.BuildRecord(
                typeof(SurveyInvitation),
                [
                    ("SurveyName", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The technical name of the survey.")),
                    ("CollectorName", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The name of the survey's invitation list the invitation belongs to; without it, or when the survey has no list of that name, the list's id is kept when it is one of the survey's invitation lists, otherwise the survey's first invitation list is used.")),
                    ("UserName", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The user name of the person invited; the user must be on the site.")),
                    ("TokenHash", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The SHA-256 of the personal link's token; the token itself never travels.")),
                ],
                nameof(SurveyInvitation.UserId),
                nameof(SurveyInvitation.SurveyId))
            .Required("SurveyName");

        return RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [(SurveysRecipeSteps.InvitationsSection, RecipeStepSchemaBuilders.Array(invitation).Description("The invitations, matched by id."))],
            [SurveysRecipeSteps.InvitationsSection]);
    }
}
