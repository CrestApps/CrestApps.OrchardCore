using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Waivers.Services;

/// <summary>
/// Builds the address of the page where a signed-in user signs the documents a person still needs, for a module that
/// gates on <see cref="IWaiverComplianceService"/>.
/// </summary>
public static class WaiverLinks
{
    /// <summary>
    /// Builds the address that walks the signed-in user through each document the person still needs, one after the
    /// other, then sends them to the return address.
    /// </summary>
    /// <param name="party">The person to sign for; empty for the signed-in user.</param>
    /// <param name="documentIds">The documents needed; empty for every active document.</param>
    /// <param name="returnUrl">A local address to go back to once everything is signed, or <see langword="null"/>.</param>
    /// <returns>An application-relative address, starting with <c>~/</c>.</returns>
    public static string Sign(PartyRef party, IEnumerable<string> documentIds = null, string returnUrl = null)
    {
        var query = new List<string>();

        if (!party.IsEmpty)
        {
            query.Add("for=" + Uri.EscapeDataString(party.ToString()));
        }

        var ids = documentIds?.Where(id => !string.IsNullOrWhiteSpace(id)).ToArray() ?? [];

        if (ids.Length > 0)
        {
            query.Add("documents=" + Uri.EscapeDataString(string.Join(',', ids)));
        }

        if (!string.IsNullOrEmpty(returnUrl))
        {
            query.Add("returnUrl=" + Uri.EscapeDataString(returnUrl));
        }

        return query.Count == 0
            ? WaiversConstants.SignPath
            : WaiversConstants.SignPath + "?" + string.Join('&', query);
    }
}
