using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Schema for the "ConsentGrants" recipe step of the Consent Records feature: adds the consents people gave, each with
/// its wording. A consent that is on record already isn't added again, and a step never undoes a person's stop.
/// </summary>
public sealed class ConsentGrantsRecipeStep : RecipeStepSchemaBase
{
    /// <inheritdoc/>
    public override string Name => "ConsentGrants";

    /// <inheritdoc/>
    protected override JsonSchema CreateSchema()
    {
        var grant = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("A consent. A given one needs its exact wording and how it was given; an implied one needs its basis.")
            .Properties(
                ("Channel", RecipeStepSchemaBuilders.SuggestedString(["Phone", "SMS", "Email"])
                    .Description("What the consent is for: calls, texts or e-mails.")),
                ("Address", RecipeStepSchemaBuilders.String()
                    .MinLength(1)
                    .Description("The phone number in E.164 form, or the e-mail address.")),
                ("ContactKind", Optional("The kind of the record the person is, such as 'Contact' or 'Customer'.")),
                ("ContactId", Optional("The id of the record the person is.")),
                ("Kind", new JsonSchemaBuilder()
                    .Type(SchemaValueType.String)
                    .Enum("Implied", "Express", "ExpressWritten")
                    .Description("How the person agreed: in writing, by word, or not at all but implied by what they did.")),
                ("Basis", Optional("Why an implied consent is implied: 'purchase', 'inquiry' or 'relationship'.")),
                ("Purposes", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.SuggestedString(["Marketing", "Informational", "Transactional"]))
                    .MinItems(1)
                    .Description("The purposes the wording names.")),
                ("Technologies", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.SuggestedString(["AutomatedDialing", "ArtificialVoice", "PrerecordedVoice"]))
                    .Description("The technologies the wording names.")),
                ("Seller", Optional("The company the consent was given to; empty for the site itself.")),
                ("Method", Optional("How it was given: 'WebForm', 'Paper', 'Signature', 'PhoneCall', 'Message' or 'InPerson'.")),
                ("Wording", Optional("The exact wording the person agreed to.")),
                ("Form", Optional("Where the person agreed, such as the page.")),
                ("EvidenceLocation", Optional("Where the proof is kept.")),
                ("GivenUtc", RecipeStepSchemaBuilders.String()
                    .Format(Formats.DateTime)
                    .Description("When it was given, in UTC.")),
                ("EndsUtc", Optional("When it ends, in UTC. An implied consent without one takes the end the law gives it.")),
                ("RevokedUtc", Optional("When it was withdrawn, in UTC. The imported consent is then withdrawn too.")),
                ("RevocationReason", Optional("Why it was withdrawn.")))
            .Required("Channel", "Address", "Kind", "Purposes", "GivenUtc")
            .AdditionalProperties(true);

        return RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                ("Grants", RecipeStepSchemaBuilders.Array(grant)
                    .Description("The consents to add.")),
            ],
            ["Grants"]);
    }

    private static JsonSchemaBuilder Optional(string description)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.String | SchemaValueType.Null)
            .Description(description);
}
