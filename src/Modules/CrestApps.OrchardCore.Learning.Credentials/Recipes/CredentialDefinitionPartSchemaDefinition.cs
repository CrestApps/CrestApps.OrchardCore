using CrestApps.OrchardCore.Learning.Credentials.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Credentials.Recipes;

/// <summary>
/// Describes <see cref="CredentialDefinitionPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class CredentialDefinitionPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(CredentialDefinitionPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "What a digital credential says its holder achieved, and the rules that award it. The image is the media field Image of the credential definition type's own part.",
            (nameof(CredentialDefinitionPart.Description), Text("The description of the achievement, as plain text.")),
            (nameof(CredentialDefinitionPart.Criteria), Text("The criteria narrative: what a person did to earn the credential.")),
            (nameof(CredentialDefinitionPart.AchievementType), Text("The Open Badges 3.0 achievement type, such as Badge or Certificate.")),
            (nameof(CredentialDefinitionPart.Tags), TextList("The tags of the achievement.")),
            (nameof(CredentialDefinitionPart.Alignments), ListOf(Record(
                "An Open Badges 3.0 alignment: a node of an outside framework, such as a competency, that the achievement meets.",
                (nameof(CredentialAlignment.TargetName), Text("The name of the node.")),
                (nameof(CredentialAlignment.TargetUrl), Text("The address of the node.")),
                (nameof(CredentialAlignment.TargetDescription), Text("A short description of the node.")),
                (nameof(CredentialAlignment.TargetFramework), Text("The name of the framework.")),
                (nameof(CredentialAlignment.TargetCode), Text("The code of the node in its framework.")),
                (nameof(CredentialAlignment.TargetType), Text("The Open Badges 3.0 alignment target type, such as ceasn:Competency."))), "The alignments of the achievement to outside frameworks.")),
            (nameof(CredentialDefinitionPart.SkillId), Text("The id of the Skills skill the achievement aligns to, when Skills is on.")),
            (nameof(CredentialDefinitionPart.CertificationId), Text("The id of the Skills certification the achievement aligns to, when Skills is on.")),
            (nameof(CredentialDefinitionPart.ValidityMonths), WholeNumber("How many months an award stays valid, or null when it does not expire.", optional: true)),
            (nameof(CredentialDefinitionPart.Rules), ListOf(Record(
                "One rule of a credential definition: a kind (an open string such as CourseCompleted) and its target.",
                (nameof(CredentialAwardRule.Kind), Text("The kind of the rule.")),
                (nameof(CredentialAwardRule.TargetId), Text("The id of what the rule watches, such as a course's content item id."))), "The rules that award the credential. Any one of them awards it.")));
}
