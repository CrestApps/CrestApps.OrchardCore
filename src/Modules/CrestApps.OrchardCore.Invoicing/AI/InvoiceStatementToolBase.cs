using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// The tool that reads a customer's statement and the one that sends it: both ask for it as the Statements page does, with
/// the same arguments, so what is read first is what is sent.
/// </summary>
internal abstract class InvoiceStatementToolBase : InvoiceAIToolBase
{
    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "customer": { "type": "string", "description": "The customer as a party, such as Account:7 or User:42: getInvoice's billTo.party." },
            "kind": { "type": "string", "enum": ["openItem", "activity"], "description": "openItem lists what the customer still owes with how late each invoice is; activity lists what was charged and paid in a period, with the balance before and after. openItem when not given." },
            "from": { "type": "string", "description": "activity only: the first day of the period, as yyyy-MM-dd; the first of the month of 'to' when not given." },
            "to": { "type": "string", "description": "The statement's date (the last day of the period), as yyyy-MM-dd; today when not given." },
            "currency": { "type": "string", "description": "Only this three-letter currency, when the customer is billed in several." }
          },
          "required": ["customer"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <summary>
    /// Reads the statement a call asks for. It is dated today unless asked, and an activity statement starts on the first of
    /// that month unless asked.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="services">The services of the call.</param>
    /// <returns>The statement to build, or why it can't be read.</returns>
    protected static async Task<(InvoiceStatementRequest Request, string Error)> ReadRequestAsync(AIFunctionArguments arguments, IServiceProvider services)
    {
        if (!PartyRef.TryParse(Read(arguments, "customer"), out var party) || party.IsEmpty)
        {
            return (null, "give the customer as a party, such as Account:7 or User:42, from findParty or getInvoice's billTo.party.");
        }

        var kind = Read(arguments, "kind")?.ToLowerInvariant() switch
        {
            null or "openitem" => InvoiceStatementKind.OpenItem,
            "activity" => InvoiceStatementKind.Activity,
            _ => (InvoiceStatementKind?)null,
        };

        if (kind is null)
        {
            return (null, "the kind must be openItem or activity.");
        }

        if (!TryReadDate(arguments, "from", out var from) || !TryReadDate(arguments, "to", out var to))
        {
            return (null, "write dates as yyyy-MM-dd.");
        }

        to ??= await TodayAsync(services);
        from = kind == InvoiceStatementKind.Activity ? from ?? new DateOnly(to.Value.Year, to.Value.Month, 1) : null;

        if (from > to)
        {
            return (null, "the period starts after it ends.");
        }

        var currency = Read(arguments, "currency")?.ToUpperInvariant();

        return currency is { Length: not 3 }
            ? (null, "the currency must be a three-letter code, such as USD.")
            : (new InvoiceStatementRequest
            {
                Party = party,
                Kind = kind.Value,
                From = from,
                To = to.Value,
                Currency = currency,
            }, null);
    }

    /// <summary>
    /// Tells how late what the customer owes is.
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <returns>The amounts by how late they are.</returns>
    protected static object DescribeAging(InvoiceStatement statement)
        => new
        {
            notDue = statement.Aging[0],
            days1To30 = statement.Aging[1],
            days31To60 = statement.Aging[2],
            days61To90 = statement.Aging[3],
            over90 = statement.Aging[4],
        };
}
