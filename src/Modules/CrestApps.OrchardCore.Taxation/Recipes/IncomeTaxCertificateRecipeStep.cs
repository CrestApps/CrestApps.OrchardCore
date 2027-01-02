using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Json.Schema;

namespace CrestApps.OrchardCore.Taxation.Recipes;

/// <summary>
/// Imports the withholding certificates, matched by id and then by jurisdiction and first day.
/// </summary>
internal sealed class IncomeTaxCertificateRecipeStep : CatalogRecipeStep<IncomeTaxCertificate>
{
    public const string EntriesName = "Certificates";

    private readonly IIncomeTaxCertificateManager _manager;

    public IncomeTaxCertificateRecipeStep(IIncomeTaxCertificateManager manager)
        : base(TaxationConstants.IncomeTaxCertificateRecipeStepName, EntriesName, manager)
    {
        _manager = manager;
    }

    protected override async ValueTask<IncomeTaxCertificate> FindExistingAsync(string id, JsonObject data)
    {
        if (await base.FindExistingAsync(id, data) is { } byId)
        {
            return byId;
        }

        var jurisdiction = Text(nameof(IncomeTaxCertificate.Jurisdiction));
        var from = Text(nameof(IncomeTaxCertificate.EffectiveFrom));

        return (await _manager.ListAsync()).FirstOrDefault(certificate => string.Equals(certificate.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase)
            && certificate.EffectiveFrom?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) == from);

        string Text(string name)
            => data[name]?.GetValue<string>()?.Trim() is { Length: > 0 } text ? text : null;
    }
}

/// <summary>
/// Describes the "IncomeTaxCertificates" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class IncomeTaxCertificateRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => TaxationConstants.IncomeTaxCertificateRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(TaxationConstants.IncomeTaxCertificateRecipeStepName).Description("Recipe step discriminator. Must be 'IncomeTaxCertificates'.")),
                (IncomeTaxCertificateRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            (nameof(IncomeTaxCertificate.ItemId), Text("The certificate's 26-character id; omit it to match by jurisdiction and first day, or create one.")),
                            (nameof(IncomeTaxCertificate.Jurisdiction), Text("The jurisdiction, such as US or US-GA, or US-* for every state with no certificate of its own.")),
                            (nameof(IncomeTaxCertificate.Name), Text("The name, such as Form G-4 (Georgia).")),
                            (nameof(IncomeTaxCertificate.ExemptionEndsMonth), Whole("The month of the last day, in the year after, on which a claim to be exempt holds; omit it when a claim holds until it is replaced.")),
                            (nameof(IncomeTaxCertificate.ExemptionEndsDay), Whole("The day of that month.")),
                            (nameof(IncomeTaxCertificate.EffectiveFrom), Text("The first day the form is used (yyyy-MM-dd); omit it when it always has been.")),
                            (nameof(IncomeTaxCertificate.EffectiveTo), Text("The last day the form is used (yyyy-MM-dd).")),
                            (nameof(IncomeTaxCertificate.Fields), new JsonSchemaBuilder()
                                .Type(SchemaValueType.Array)
                                .Items(new JsonSchemaBuilder()
                                    .Type(SchemaValueType.Object)
                                    .Properties(
                                        (nameof(IncomeTaxCertificateField.Name), Text("The stored name the withholding method reads, such as FilingStatus, Allowances, ExtraWithholding or Exempt.")),
                                        (nameof(IncomeTaxCertificateField.Label), Text("What people see, in the form's words.")),
                                        (nameof(IncomeTaxCertificateField.Kind), new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(Enum.GetNames<ElectionFieldKind>()).Description("The kind of value.")),
                                        (nameof(IncomeTaxCertificateField.ByPayer), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the employer enters it and the person doesn't see it.")),
                                        (nameof(IncomeTaxCertificateField.Choices), new JsonSchemaBuilder()
                                            .Type(SchemaValueType.Array)
                                            .Items(new JsonSchemaBuilder()
                                                .Type(SchemaValueType.Object)
                                                .Properties(
                                                    (nameof(IncomeTaxCertificateChoice.Value), Text("The stored value, such as Married.")),
                                                    (nameof(IncomeTaxCertificateChoice.Label), Text("What people see.")))
                                                .Required(nameof(IncomeTaxCertificateChoice.Value), nameof(IncomeTaxCertificateChoice.Label)))
                                            .Description("The choices, for the kind Choice.")))
                                    .Required(nameof(IncomeTaxCertificateField.Name), nameof(IncomeTaxCertificateField.Label), nameof(IncomeTaxCertificateField.Kind)))
                                .Description("The lines of the form, in order.")))
                        .Required(nameof(IncomeTaxCertificate.Jurisdiction), nameof(IncomeTaxCertificate.Name), nameof(IncomeTaxCertificate.Fields))
                        .AdditionalProperties(true))
                    .Description("The withholding certificates to create or update.")))
            .Required("name", IncomeTaxCertificateRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String).Description(description);

    private static JsonSchemaBuilder Whole(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description(description);
}
