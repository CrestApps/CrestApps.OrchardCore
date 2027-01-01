using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Json.Schema;

namespace CrestApps.OrchardCore.Taxation.Recipes;

/// <summary>
/// Imports the taxes a site is expected to have rules for, matched by id and then by tax code.
/// </summary>
internal sealed class IncomeTaxCoverageRecipeStep : CatalogRecipeStep<IncomeTaxCoverage>
{
    public const string EntriesName = "Taxes";

    private readonly IIncomeTaxCoverageManager _manager;

    public IncomeTaxCoverageRecipeStep(IIncomeTaxCoverageManager manager)
        : base(TaxationConstants.IncomeTaxCoverageRecipeStepName, EntriesName, manager)
    {
        _manager = manager;
    }

    protected override async ValueTask<IncomeTaxCoverage> FindExistingAsync(string id, JsonObject data)
        => await base.FindExistingAsync(id, data) ?? await _manager.FindByTaxCodeAsync(data[nameof(IncomeTaxCoverage.TaxCode)]?.GetValue<string>());
}

/// <summary>
/// Describes the "IncomeTaxCoverage" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class IncomeTaxCoverageRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => TaxationConstants.IncomeTaxCoverageRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(TaxationConstants.IncomeTaxCoverageRecipeStepName).Description("Recipe step discriminator. Must be 'IncomeTaxCoverage'.")),
                (IncomeTaxCoverageRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            (nameof(IncomeTaxCoverage.ItemId), Text("The tax's 26-character id; omit it to match by tax code, or create one.")),
                            (nameof(IncomeTaxCoverage.TaxCode), Text("The tax's code, the same as on its income tax rules, such as US-FIT.")),
                            (nameof(IncomeTaxCoverage.Jurisdiction), Text("The jurisdiction, such as US, US-CA or US-NY-NYC.")),
                            (nameof(IncomeTaxCoverage.CollectedBy), Text("The jurisdiction whose registration covers the tax when it isn't its own, such as US-NY for a tax of New York City.")),
                            (nameof(IncomeTaxCoverage.Category), Text("The tax category whose income is taxed: IncomeTax (the default), SocialInsurance, Unemployment or one a country pack adds.")),
                            (nameof(IncomeTaxCoverage.ByPlaceOfWork), Flag("Whether the tax goes by where the person works, never where they live.")),
                            (nameof(IncomeTaxCoverage.ExceptJurisdictions), new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("Jurisdictions whose people the tax doesn't apply to, such as CA-QC for the Canada Pension Plan.")),
                            (nameof(IncomeTaxCoverage.Optional), Flag("Whether only some employers or people owe the tax, so a missing rule is a warning and the pay run goes on.")),
                            (nameof(IncomeTaxCoverage.HasUnlistedPlaces), Flag("Whether cities, counties or districts of the jurisdiction tax pay without being in the list.")),
                            (nameof(IncomeTaxCoverage.EffectiveFrom), Text("The first pay date the tax is owed on (yyyy-MM-dd); omit it when it always has been.")),
                            (nameof(IncomeTaxCoverage.EffectiveTo), Text("The last pay date the tax is owed on (yyyy-MM-dd).")))
                        .Required(nameof(IncomeTaxCoverage.TaxCode), nameof(IncomeTaxCoverage.Jurisdiction))
                        .AdditionalProperties(true))
                    .Description("The taxes to create or update.")))
            .Required("name", IncomeTaxCoverageRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String).Description(description);

    private static JsonSchemaBuilder Flag(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description(description);
}
