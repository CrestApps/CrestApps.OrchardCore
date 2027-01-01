using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Recipes.Core;
using Json.Schema;

namespace CrestApps.OrchardCore.Payroll.Recipes;

/// <summary>
/// Imports the layouts of the agencies' files, matched by id and then by state and first day.
/// </summary>
internal sealed class PayrollFileLayoutsRecipeStep : CatalogRecipeStep<PayrollFileLayout>
{
    public const string EntriesName = "Layouts";

    private readonly IPayrollFileLayoutManager _manager;

    public PayrollFileLayoutsRecipeStep(IPayrollFileLayoutManager manager)
        : base(PayrollConstants.PayrollFileLayoutsRecipeStepName, EntriesName, manager)
    {
        _manager = manager;
    }

    protected override async ValueTask<PayrollFileLayout> FindExistingAsync(string id, JsonObject data)
        => await base.FindExistingAsync(id, data)
            ?? (await _manager.ListAsync()).FirstOrDefault(layout => string.Equals(layout.Format.ToString(), data[nameof(PayrollFileLayout.Format)]?.GetValue<string>(), StringComparison.OrdinalIgnoreCase)
                && string.Equals(layout.File, data[nameof(PayrollFileLayout.File)]?.GetValue<string>(), StringComparison.OrdinalIgnoreCase)
                && layout.FirstYear == data[nameof(PayrollFileLayout.FirstYear)]?.GetValue<int>());
}

/// <summary>
/// Describes the "PayrollFileLayouts" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class PayrollFileLayoutsRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => PayrollConstants.PayrollFileLayoutsRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(PayrollConstants.PayrollFileLayoutsRecipeStepName).Description("Recipe step discriminator. Must be 'PayrollFileLayouts'.")),
                (PayrollFileLayoutsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            (nameof(PayrollFileLayout.ItemId), Text("The 26-character id; omit it to match by kind, file and first year, or create one.")),
                            (nameof(PayrollFileLayout.Format), Text("The kind of file.").Enum(Enum.GetNames<PayrollFileLayoutFormat>())),
                            (nameof(PayrollFileLayout.File), Text("Whose file it is: a state, such as US-OH, a program of it, such as US-WA-PFML, or US.")),
                            (nameof(PayrollFileLayout.Name), Text("The name, such as Ohio.")),
                            (nameof(PayrollFileLayout.FirstYear), Integer("The first year it is for; omit it when it has none.")),
                            (nameof(PayrollFileLayout.LastYear), Integer("The last year it is for; omit it while it is taken.")),
                            (nameof(PayrollFileLayout.Layout), new JsonSchemaBuilder().Type(SchemaValueType.Object).AdditionalProperties(true).Description("The records, positions and columns; its members depend on the kind of file.")),
                            (nameof(PayrollFileLayout.SourceTitle), Text("The title and edition of the agency's document.")),
                            (nameof(PayrollFileLayout.SourceUrl), Text("The address of the agency's document.")))
                        .Required(nameof(PayrollFileLayout.Format), nameof(PayrollFileLayout.File), nameof(PayrollFileLayout.Name), nameof(PayrollFileLayout.Layout))
                        .AdditionalProperties(true))
                    .Description("The records to create or update.")))
            .Required("name", PayrollFileLayoutsRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String).Description(description);

    private static JsonSchemaBuilder Integer(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description(description);
}
