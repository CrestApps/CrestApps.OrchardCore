using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Billing;
using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Lists the tracked time of a person that isn't billed yet, and puts the chosen entries on a draft invoice at an hourly
/// rate, as the Unbilled time card of its page does.
/// </summary>
internal sealed class AddTimeToInvoiceTool : BillableWorkToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "addTimeToInvoice";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "invoice": { "type": "string", "description": "The draft invoice, by its id from draftInvoice or findInvoices." },
            "userId": { "type": "string", "description": "Whose tracked time, by their user id." },
            "hourlyRate": { "type": "number", "description": "The price of an hour, in the invoice's currency. Ask the user when they gave none." },
            "from": { "type": "string", "description": "The first day of the work, as yyyy-MM-dd." },
            "through": { "type": "string", "description": "The last day of the work, as yyyy-MM-dd." },
            "entries": { "type": "array", "items": { "type": "string" }, "description": "The ids of the time entries to add. Without entries and all, the person's unbilled time is listed and nothing is added." },
            "all": { "type": "boolean", "description": "True to add all of the person's unbilled time in these days. Time entries don't say which customer they were for, so look at the list first." }
          },
          "required": ["invoice", "userId", "hourlyRate"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Puts a person's unbilled tracked time on a draft invoice as lines of hours at an hourly rate: the entries given, or all in the days given. With neither, it lists the unbilled entries and adds nothing. Time an invoice bills already or an agreement pays for isn't offered, and an entry is never billed twice.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override string Source => TimeTrackerBillableSource.SourceType;

    /// <inheritdoc/>
    protected override string IdsArgument => "entries";

    /// <inheritdoc/>
    protected override string ReadQuery(AIFunctionArguments arguments, BillableQuery query)
    {
        if (!TryReadDecimal(arguments, "hourlyRate", out var rate) || rate is not > 0m)
        {
            return "give hourlyRate as a number above zero.";
        }

        if (!TryReadDate(arguments, "from", out var from) || !TryReadDate(arguments, "through", out var through) || from > through)
        {
            return "give from and through as yyyy-MM-dd, from on or before through.";
        }

        query.UserId = Read(arguments, "userId");
        query.HourlyRate = rate;
        query.From = from;
        query.Through = through;

        return query.UserId is null ? "say whose time it is with userId." : null;
    }
}
