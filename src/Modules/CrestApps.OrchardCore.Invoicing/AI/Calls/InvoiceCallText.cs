using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;

namespace CrestApps.OrchardCore.Invoicing.AI.Calls;

/// <summary>
/// What the describers of the invoicing tools' calls share.
/// </summary>
internal static class InvoiceCallText
{
    /// <summary>
    /// Finds an invoice by its number or its id, as the tools do.
    /// </summary>
    /// <param name="invoices">The invoices.</param>
    /// <param name="key">The number or the id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The invoice, or <see langword="null"/>.</returns>
    public static async Task<Invoice> FindAsync(IInvoiceManager invoices, string key, CancellationToken cancellationToken)
        => string.IsNullOrWhiteSpace(key)
            ? null
            : await invoices.FindByNumberAsync(key, cancellationToken) ?? await invoices.FindByIdAsync(key, cancellationToken);

    /// <summary>
    /// Names who a document is billed to.
    /// </summary>
    /// <param name="party">The party.</param>
    /// <returns>The name, the e-mail address, or the party itself when it has neither.</returns>
    public static string Customer(DocumentParty party)
        => FirstText(party?.Contact?.Name, party?.Contact?.Email, party?.Party.ToString());

    /// <summary>
    /// Lists the addresses a document is e-mailed to: the bill-to's own and the ones that get a copy.
    /// </summary>
    /// <param name="party">The party.</param>
    /// <returns>The addresses, or <see langword="null"/> when the bill-to has none.</returns>
    public static string Recipients(DocumentParty party)
    {
        // Without an address of its own the customer is sent nothing, and then nobody gets a copy either.
        if (string.IsNullOrWhiteSpace(party?.Contact?.Email))
        {
            return null;
        }

        var addresses = new[] { party.Contact.Email }.Concat(party.CopyTo ?? []).Where(address => !string.IsNullOrWhiteSpace(address)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        return string.Join(", ", addresses);
    }

    private static string FirstText(params string[] texts)
        => texts.FirstOrDefault(text => !string.IsNullOrWhiteSpace(text)) ?? "?";
}
