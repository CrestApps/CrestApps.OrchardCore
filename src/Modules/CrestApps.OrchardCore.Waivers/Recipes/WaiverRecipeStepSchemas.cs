using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Waivers.Recipes;

/// <summary>
/// The schema of the <c>WaiverDocuments</c> recipe step.
/// </summary>
internal sealed class WaiverDocumentsRecipeStepSchema : RecipeStepSchemaBase
{
    /// <inheritdoc/>
    public override string Name => WaiversConstants.RecipeSteps.Documents;

    /// <inheritdoc/>
    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (WaiverDocumentsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The document id; omit it to create one.")),
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name, unique among the documents.")),
                            ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("A short description shown to the people asked to sign it.")),
                            ("IsActive", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether it is in use; a retired document is not offered for signing.")),
                            ("SignatureMethods", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Integer).Description("The ways it may be signed: 'Typed', 'Drawn', 'Click' (ticking a box), or several with commas, such as 'Typed, Drawn'.")),
                            ("AskOnlyWhereNeeded", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether only the features that need it ask for it, such as a checkout.")),
                            ("AllowSigningOnBehalf", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether a parent or guardian may sign it for someone in their care.")),
                            ("ResignInterval", new JsonSchemaBuilder()
                                .Type(SchemaValueType.Object | SchemaValueType.Null)
                                .Properties(
                                    ("Kind", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Never", "Days", "Months", "Season").Description("How often it is signed again.")),
                                    ("Value", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description("The days or months a signature counts for.")),
                                    ("SeasonStartMonth", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Maximum(12).Description("The month a season starts in.")),
                                    ("SeasonStartDay", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Maximum(31).Description("The day of the month a season starts on.")))
                                .Description("How often it must be signed again.")),
                            ("Versions", new JsonSchemaBuilder()
                                .Type(SchemaValueType.Array)
                                .MinItems(1)
                                .Items(new JsonSchemaBuilder()
                                    .Type(SchemaValueType.Object)
                                    .Properties(
                                        ("Number", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Description("The version number, higher than the one before.")),
                                        ("Body", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The text, as HTML; it is sanitized.")),
                                        ("RequiresResign", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether everyone who signed an earlier version must sign this one.")),
                                        ("ChangeNote", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("What changed from the version before.")),
                                        ("PublishedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.DateTime).Description("When it was published, in UTC.")),
                                        ("PublishedByUserId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The id of the user who published it.")))
                                    .Required("Number", "Body"))
                                .Description("The published versions of the text, oldest first.")),
                            ("Properties", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("The settings other modules keep, by name.")))
                        .Required("Name", "Versions")
                        .AdditionalProperties(true))
                    .Description("The waiver documents to create or update by id.")),
            ],
            [WaiverDocumentsRecipeStep.EntriesName]);
}

/// <summary>
/// The schema of the <c>WaiverSignatures</c> recipe step.
/// </summary>
internal sealed class WaiverSignaturesRecipeStepSchema : RecipeStepSchemaBase
{
    /// <inheritdoc/>
    public override string Name => WaiversConstants.RecipeSteps.Signatures;

    /// <inheritdoc/>
    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (WaiverSignaturesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The signature id; omit it to create one.")),
                            ("DocumentId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The id of the document signed.")),
                            ("VersionNumber", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Description("The number of the version signed.")),
                            ("SignedFor", new JsonSchemaBuilder()
                                .Type(SchemaValueType.Object)
                                .Properties(
                                    ("Kind", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The kind of party, such as 'User' or 'Dependent'.")),
                                    ("Id", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The party's id in its kind.")))
                                .Required("Kind", "Id")
                                .Description("The person the signature is for.")),
                            ("SignedForName", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The full name of the person the signature is for.")),
                            ("SignerUserId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The id of the user who signed.")),
                            ("SignerName", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The signer's full name.")),
                            ("Relationship", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Self", "Parent", "LegalGuardian", "Other").Description("Who the signer is to the person.")),
                            ("Method", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Typed", "Drawn", "Click").Description("How it was signed.")),
                            ("TypedSignature", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The name typed to sign.")),
                            ("DrawnSignature", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The drawn signature, as a PNG data URL.")),
                            ("SignedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.DateTime).Description("When it was signed, in UTC.")),
                            ("Evidence", new JsonSchemaBuilder()
                                .Type(SchemaValueType.Object | SchemaValueType.Null)
                                .Properties(
                                    ("Method", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("How the person agreed, such as 'Typed' or 'Drawn'.")),
                                    ("SignerName", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The name the person signed as.")),
                                    ("DocumentTitle", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The title of the document signed.")),
                                    ("DocumentVersion", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The version of the document signed.")),
                                    ("DocumentSha256", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The SHA-256 of the exact text signed, as lowercase hex.")),
                                    ("ConsentText", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The statement the person agreed to, as shown.")),
                                    ("Address", new JsonSchemaBuilder()
                                        .Type(SchemaValueType.Object | SchemaValueType.Null)
                                        .Properties(
                                            ("Mode", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Disabled", "Hashed", "PlainText", "Encrypted").Description("How the address is kept.")),
                                            ("Value", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The address, kept that way.")))
                                        .Description("The network address it was signed from, kept the way the Signatures settings said then. An encrypted address can only be read on the site that encrypted it.")),
                                    ("UserAgent", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The browser it was signed with.")),
                                    ("SignedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.DateTime).Description("When it was signed, in UTC.")))
                                .AdditionalProperties(true)
                                .Description("The evidence of the signature, as exported. Keep it unchanged; signatures made before it was kept have none.")),
                            ("WithdrawnUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.DateTime).Description("When it was withdrawn, in UTC.")),
                            ("WithdrawnByUserId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The id of the user who withdrew it.")),
                            ("WithdrawnReason", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("Why it was withdrawn.")))
                        .Required("DocumentId", "VersionNumber", "SignedFor", "SignerName", "SignedUtc")
                        .AdditionalProperties(true))
                    .Description("The signatures to create or update by id.")),
            ],
            [WaiverSignaturesRecipeStep.EntriesName]);
}
