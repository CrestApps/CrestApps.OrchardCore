using System.Net;
using CrestApps.Core;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Proposals.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Tells the person who signed a proposal that it was closed without an agreement, and why.
/// </summary>
internal sealed class ProposalClosedEmail
{
    private readonly ITemplatedEmailSender _email;
    private readonly EstimateShareLinkService _links;
    internal readonly IStringLocalizer S;

    public ProposalClosedEmail(ITemplatedEmailSender email, EstimateShareLinkService links, IStringLocalizer<ProposalClosedEmail> stringLocalizer)
    {
        _email = email;
        _links = links;
        S = stringLocalizer;
    }

    /// <summary>
    /// Sends the e-mail.
    /// </summary>
    /// <returns>Whether it was sent, or <see langword="null"/> when there is no way to: no address, or no e-mail.</returns>
    public async Task<bool?> SendAsync(Estimate estimate)
    {
        var signer = estimate.GetProposalOffer()?.Signer;
        var conversion = estimate.GetProposalConversion();

        if (string.IsNullOrEmpty(signer?.Email) || !_email.CanSend)
        {
            return null;
        }

        var url = await _links.CreateUrlAsync(estimate);

        return await _email.SendAsync(new TemplatedEmail
        {
            Kind = ProposalsConstants.ClosedEmailKind,
            To = signer.Email,
            Culture = estimate.Culture,
            Reference = estimate.Number,
            Source = ProposalSignatures.OwnerOf(estimate.ItemId),
        }, _ => Task.FromResult(BuildContent(estimate, signer.Name, conversion.ClosedReason, url)), CancellationToken.None);
    }

    private TemplatedEmailContent BuildContent(Estimate estimate, string name, string reason, string url)
    {
        string[] lines =
        [
            S["Hello {0},", name],
            S["You signed proposal {0}. We closed it without an agreement, so nothing starts and nothing is billed from it.", estimate.Number],
            S["Reason: {0}", reason],
            S["You can still download what you signed."],
        ];

        return new TemplatedEmailContent
        {
            Subject = S["Proposal {0} was closed", estimate.Number],
            Text = string.Join("\n\n", [.. lines, url]),
            Html = string.Concat(lines.Select(line => $"<p>{WebUtility.HtmlEncode(line)}</p>"))
                + $"<p><a href=\"{WebUtility.HtmlEncode(url)}\">{WebUtility.HtmlEncode(S["Open the proposal"].Value)}</a></p>",
            Values = new Dictionary<string, string>
            {
                ["SignerName"] = name,
                ["Number"] = estimate.Number,
                ["Reason"] = reason,
                ["ViewUrl"] = url,
            },
        };
    }
}
