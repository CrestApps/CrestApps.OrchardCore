using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Json.Schema;

namespace CrestApps.OrchardCore.Taxation.Recipes;

/// <summary>
/// Imports the agreements between states, matched by id and then by the two states and the first day.
/// </summary>
internal sealed class IncomeTaxReciprocityRecipeStep : CatalogRecipeStep<IncomeTaxReciprocity>
{
    public const string EntriesName = "Agreements";

    private readonly IIncomeTaxReciprocityManager _manager;

    public IncomeTaxReciprocityRecipeStep(IIncomeTaxReciprocityManager manager)
        : base(TaxationConstants.IncomeTaxReciprocityRecipeStepName, EntriesName, manager)
    {
        _manager = manager;
    }

    protected override async ValueTask<IncomeTaxReciprocity> FindExistingAsync(string id, JsonObject data)
    {
        if (await base.FindExistingAsync(id, data) is { } byId)
        {
            return byId;
        }

        var home = Text(nameof(IncomeTaxReciprocity.Home));
        var work = Text(nameof(IncomeTaxReciprocity.Work));
        var from = Text(nameof(IncomeTaxReciprocity.EffectiveFrom));

        return (await _manager.ListAsync()).FirstOrDefault(agreement => string.Equals(agreement.Home, home, StringComparison.OrdinalIgnoreCase)
            && string.Equals(agreement.Work, work, StringComparison.OrdinalIgnoreCase)
            && agreement.EffectiveFrom?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) == from);

        string Text(string name)
            => data[name]?.GetValue<string>()?.Trim() is { Length: > 0 } text ? text : null;
    }
}

/// <summary>
/// Describes the "IncomeTaxReciprocity" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class IncomeTaxReciprocityRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => TaxationConstants.IncomeTaxReciprocityRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(TaxationConstants.IncomeTaxReciprocityRecipeStepName).Description("Recipe step discriminator. Must be 'IncomeTaxReciprocity'.")),
                (IncomeTaxReciprocityRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            (nameof(IncomeTaxReciprocity.ItemId), Text("The agreement's 26-character id; omit it to match by the two states and the first day, or create one.")),
                            (nameof(IncomeTaxReciprocity.Home), Text("The state the person lives in, such as US-PA.")),
                            (nameof(IncomeTaxReciprocity.Work), Text("The state the person works in, which doesn't withhold, such as US-NJ.")),
                            (nameof(IncomeTaxReciprocity.Certificate), Text("The form the person gives the employer, such as NJ-165.")),
                            (nameof(IncomeTaxReciprocity.EffectiveFrom), Text("The first pay date it applies to (yyyy-MM-dd); omit it when it always has.")),
                            (nameof(IncomeTaxReciprocity.EffectiveTo), Text("The last pay date it applies to (yyyy-MM-dd).")),
                            (nameof(IncomeTaxReciprocity.SourceId), Text("The id of the official document it comes from, in the register that ships with the income tax rules.")),
                            (nameof(IncomeTaxReciprocity.SourcePage), Text("The page of the document.")))
                        .Required(nameof(IncomeTaxReciprocity.Home), nameof(IncomeTaxReciprocity.Work))
                        .AdditionalProperties(true))
                    .Description("The agreements between states to create or update.")))
            .Required("name", IncomeTaxReciprocityRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String).Description(description);
}
