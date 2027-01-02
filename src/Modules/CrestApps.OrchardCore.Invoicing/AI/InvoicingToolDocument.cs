using System.Text.Json;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Reads what the tools that change an invoicing document share: who it bills, its texts and its lines.
/// </summary>
internal static class InvoicingToolDocument
{
    private const int MaxTextLength = 2000;

    /// <summary>
    /// Reads the <c>customer</c> argument as the party the document bills, with that party's own contact.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="services">The services of the call.</param>
    /// <param name="current">Who the document bills now.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Who it bills instead, or <see langword="null"/> when that stays as it is; or why it can't be read.</returns>
    public static async Task<(DocumentParty BillTo, string Error)> ReadCustomerAsync(AIFunctionArguments arguments, IServiceProvider services, DocumentParty current, CancellationToken cancellationToken)
    {
        if (ReadText(arguments, "customer") is not { } customer)
        {
            return (null, null);
        }

        if (!PartyRef.TryParse(customer, out var party) || party.IsEmpty)
        {
            return (null, $"'{customer}' is not a party. Give it as Kind:Id, such as Account:7 or User:42, from findParty.");
        }

        if (current is not null && current.Party == party)
        {
            return (null, null);
        }

        ContactInfo contact = null;

        if (services.GetService<IPartyDirectory>() is { } directory)
        {
            var name = await directory.GetNameAsync(party, cancellationToken);

            if (name is null)
            {
                return (null, $"no customer is {customer}. Find them with findParty.");
            }

            contact = await directory.GetContactInfoAsync(party, cancellationToken) ?? new ContactInfo { Name = name };
        }

        // Nothing of the customer it billed before is kept: not the address, the tax ID or who gets a copy.
        return (new DocumentParty { Party = party, Contact = contact ?? new ContactInfo() }, null);
    }

    /// <summary>
    /// Reads the payment term a call gives, by its id or its name.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="services">The services of the call.</param>
    /// <param name="current">The payment term the document has.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The id of the payment term the document is to have, or what is wrong with the one given.</returns>
    public static async Task<(string Id, string Error)> ReadPaymentTermAsync(AIFunctionArguments arguments, IServiceProvider services, string current, CancellationToken cancellationToken)
    {
        if (!arguments.ContainsKey("paymentTermId"))
        {
            return (current, null);
        }

        if (ReadText(arguments, "paymentTermId") is not { } given || string.Equals(given, current, StringComparison.Ordinal))
        {
            return (ReadText(arguments, "paymentTermId"), null);
        }

        var terms = await services.GetRequiredService<IPaymentTermManager>().GetEnabledAsync(cancellationToken);
        var term = terms.FirstOrDefault(candidate => string.Equals(candidate.ItemId, given, StringComparison.Ordinal)) ??
            terms.FirstOrDefault(candidate => string.Equals(candidate.Name, given, StringComparison.OrdinalIgnoreCase));

        return term is null
            ? (null, $"no payment term is '{given}'. The store has: {(terms.Count == 0 ? "none" : string.Join(", ", terms.Select(candidate => candidate.Name)))}.")
            : (term.ItemId, null);
    }

    /// <summary>
    /// Writes the texts the call gives onto the form; a text given as null is cleared.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="fields">The names of the arguments, each with what takes its text.</param>
    /// <returns>Why a text can't be used, or <see langword="null"/>.</returns>
    public static string ApplyTexts(AIFunctionArguments arguments, params (string Name, Action<string> Set)[] fields)
    {
        foreach (var (name, set) in fields)
        {
            if (!arguments.ContainsKey(name))
            {
                continue;
            }

            var text = ReadText(arguments, name);

            if (text?.Length > MaxTextLength)
            {
                return $"{name} takes at most {MaxTextLength} characters.";
            }

            set(text);
        }

        return null;
    }

    /// <summary>
    /// Reads the <c>lines</c> argument: every line the document is to have, where a line with the ID of a saved one starts
    /// from that line.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="saved">The lines the document has.</param>
    /// <param name="maxLines">How many lines the document may have.</param>
    /// <returns>The lines, or <see langword="null"/> when the call gives none; or why they can't be read.</returns>
    public static (List<InvoiceLineEditViewModel> Lines, string Error) ReadLines(AIFunctionArguments arguments, IEnumerable<DocumentLine> saved, int maxLines)
    {
        if (!arguments.ContainsKey("lines"))
        {
            return (null, null);
        }

        var rows = InvoicingToolArguments.ReadArray(arguments, "lines");

        if (rows is null || rows.Count == 0 || rows.Count > maxLines)
        {
            return (null, $"give lines as a list of 1 to {maxLines} lines.");
        }

        var existing = (saved ?? []).Where(line => !string.IsNullOrEmpty(line.Id)).ToDictionary(line => line.Id, StringComparer.Ordinal);
        var lines = new List<InvoiceLineEditViewModel>();
        var used = new HashSet<string>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            if (row.ValueKind != JsonValueKind.Object)
            {
                return (null, "each line is an object with a description and a unit price, or with the id of a saved line.");
            }

            var id = ReadText(row, "id");
            DocumentLine kept = null;

            if (id is not null && !existing.TryGetValue(id, out kept))
            {
                return (null, $"there is no line with the id '{id}'.");
            }

            if (id is not null && !used.Add(id))
            {
                return (null, $"the line '{id}' is given twice.");
            }

            var (line, error) = ReadLine(row, kept);

            if (error is not null)
            {
                return (null, error);
            }

            lines.Add(line);
        }

        return (lines, null);
    }

    /// <summary>
    /// Forgets a document the call changed but did not save, so a later call in the same message reads it as stored.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="document">The document.</param>
    public static void Forget(IServiceProvider services, InvoicingDocument document)
        => services.GetRequiredService<YesSqlSession>().Detach(document, InvoicingConstants.CollectionName);

    private static (InvoiceLineEditViewModel Line, string Error) ReadLine(JsonElement row, DocumentLine kept)
    {
        var line = kept is null
            ? new InvoiceLineEditViewModel { Kind = DocumentLineKind.Item, Quantity = 1m }
            : InvoiceDraftEditor.BuildLines([kept]).Single();

        line.Name = ReadText(row, "description") ?? line.Name;

        if (string.IsNullOrEmpty(line.Name))
        {
            return (null, "every new line needs a description.");
        }

        if (Given(row, "unitPrice", out var price))
        {
            if (!InvoicingToolArguments.TryGetDecimal(price, out var unitPrice))
            {
                return (null, $"the unit price of \"{line.Name}\" must be a number.");
            }

            line.UnitPrice = unitPrice;
        }
        else if (kept is null)
        {
            return (null, $"the line \"{line.Name}\" needs a unit price.");
        }

        if (Given(row, "quantity", out var given))
        {
            if (!InvoicingToolArguments.TryGetDecimal(given, out var quantity) || quantity <= 0m)
            {
                return (null, $"the quantity of \"{line.Name}\" must be more than zero.");
            }

            line.Quantity = quantity;
        }

        return (line, null);
    }

    private static bool Given(JsonElement row, string name, out JsonElement value)
        => row.TryGetProperty(name, out value) && value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);

    private static string ReadText(JsonElement row, string name)
        => Given(row, name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString().Trim()
            : null;

    private static string ReadText(AIFunctionArguments arguments, string name)
    {
        if (!arguments.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        var text = value is JsonElement { ValueKind: not JsonValueKind.Null } element ? element.ToString() : value is JsonElement ? null : value.ToString();

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
