using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Lists the charges kept to bill the customer of a draft invoice later, and puts the chosen ones on it, as the Unbilled
/// work card of its page does.
/// </summary>
internal sealed class AddBillableChargesToInvoiceTool : BillableWorkToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "addBillableChargesToInvoice";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "invoice": { "type": "string", "description": "The draft invoice, by its id from draftInvoice or findInvoices." },
            "charges": { "type": "array", "items": { "type": "string" }, "description": "The ids of the charges to add. Without charges and all, the customer's unbilled charges are listed and nothing is added." },
            "all": { "type": "boolean", "description": "True to add all of the customer's unbilled charges." },
            "through": { "type": "string", "description": "Only charges of this day or earlier, as yyyy-MM-dd." }
          },
          "required": ["invoice"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Puts unbilled charges of a draft invoice's customer (expenses, fees and other charges kept to bill later) on it as lines: those given, or all of them. With neither, it lists them and adds nothing. Only charges in the invoice's currency are offered, and a charge is never billed twice.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override string Source => ChargesBillableSource.SourceType;

    /// <inheritdoc/>
    protected override string IdsArgument => "charges";

    /// <inheritdoc/>
    protected override string ReadQuery(AIFunctionArguments arguments, BillableQuery query)
    {
        if (!TryReadDate(arguments, "through", out var through))
        {
            return "write through as yyyy-MM-dd.";
        }

        query.Through = through;

        return null;
    }
}
