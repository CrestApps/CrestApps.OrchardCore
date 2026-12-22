using System.Globalization;
using System.Net;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Proposals.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Proposals.FollowUps;

/// <summary>
/// Reminds the person a proposal was sent to that it waits for their signature.
/// </summary>
internal sealed class ProposalFollowUpHandler : IFollowUpKindHandler
{
    private readonly IEstimateStore _estimates;
    private readonly EstimateShareLinkService _links;
    private readonly ITemplatedEmailSender _email;
    private readonly ISignatureRequestService _requests;
    private readonly IWaiverComplianceService _compliance;
    private readonly ICatalog<WaiverDocument> _waivers;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly IServiceProvider _services;
    internal readonly IStringLocalizer S;

    public ProposalFollowUpHandler(
        IEstimateStore estimates,
        EstimateShareLinkService links,
        ITemplatedEmailSender email,
        ISignatureRequestService requests,
        IWaiverComplianceService compliance,
        ICatalog<WaiverDocument> waivers,
        ISiteService siteService,
        IClock clock,
        IServiceProvider services,
        IStringLocalizer<ProposalFollowUpHandler> stringLocalizer)
    {
        _estimates = estimates;
        _links = links;
        _email = email;
        _requests = requests;
        _compliance = compliance;
        _waivers = waivers;
        _siteService = siteService;
        _clock = clock;
        _services = services;
        S = stringLocalizer;
    }

    public async Task<FollowUpStepResult> SendAsync(FollowUpStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var estimate = await _estimates.FindByIdAsync(context.FollowUp.Subject.Id, cancellationToken);

        if (estimate?.GetProposalOffer() is not { } offer || estimate.Status != EstimateStatus.Sent)
        {
            return FollowUpStepResult.Stop(S["The proposal no longer waits for a signature."]);
        }

        var signing = estimate.GetProposalSigning();
        var isSigned = estimate.GetProposalConversion() is not null
            || (await _requests.FindAsync(signing?.RequestId, cancellationToken))?.Status == SignatureRequestStatus.Signed;
        string waiverName = null;

        if (isSigned)
        {
            // Only the master agreement may still wait. A proposal signed in time doesn't expire while it does.
            if (await ProposalSignatures.HasWaiverAsync(estimate, offer, await _requests.FindAsync(signing?.WaiverRequestId, cancellationToken), _compliance, cancellationToken))
            {
                return FollowUpStepResult.Stop(S["The client signed."]);
            }

            waiverName = (await _waivers.FindByIdAsync(offer.WaiverDocumentId, cancellationToken))?.Name;
        }
        else if (estimate.ExpiryDate is { } last && last < await SiteDates.GetTodayAsync(_siteService, _clock))
        {
            return FollowUpStepResult.Stop(S["The proposal expired."]);
        }

        if (string.IsNullOrEmpty(offer.Signer.Email))
        {
            return FollowUpStepResult.Stop(S["The proposal has no e-mail address."]);
        }

        if (!_email.CanSend)
        {
            return FollowUpStepResult.Skipped(S["E-mail isn't set up."]);
        }

        if (_services.GetService<IContactOptOutResolver>() is { } optOuts
            && await optOuts.HasAddressOptedOutAsync(OmnichannelConstants.Channels.Email, offer.Signer.Email, cancellationToken))
        {
            return FollowUpStepResult.Stop(S["The person opted out of e-mail."]);
        }

        var url = await _links.CreateUrlAsync(estimate);
        var sent = await _email.SendAsync(new TemplatedEmail
        {
            Kind = FollowUpsConstants.EmailKind(ProposalsConstants.FollowUpKind),
            To = offer.Signer.Email,
            Culture = estimate.Culture,
            Reference = estimate.Number,
            Source = context.FollowUp.Subject,
        }, _ => Task.FromResult(BuildContent(estimate, offer.Signer.Name, isSigned, waiverName, url)), cancellationToken);

        return sent ? FollowUpStepResult.Sent() : FollowUpStepResult.Retry(S["The e-mail could not be sent."]);
    }

    private TemplatedEmailContent BuildContent(Estimate estimate, string name, bool isSigned, string waiverName, string url)
    {
        var expiry = isSigned ? null : estimate.ExpiryDate?.ToString("d", CultureInfo.CurrentCulture);
        var waiver = waiverName ?? S["the master agreement"].Value;
        string[] lines =
        [
            S["Hello {0},", name],
            isSigned
                ? S["Thank you for signing proposal {0}. It takes effect once you sign {1} as well. You can read and sign that online; no account is needed.", estimate.Number, waiver]
                : S["Proposal {0} is waiting for your signature. You can read and sign it online; no account is needed.", estimate.Number],
            .. expiry is null ? Array.Empty<string>() : [S["It is valid until {0}.", expiry]],
        ];

        return new TemplatedEmailContent
        {
            Subject = isSigned ? S["{0} is waiting for you", waiver] : S["Proposal {0} is waiting for you", estimate.Number],
            Text = string.Join("\n\n", [.. lines, url]),
            Html = string.Concat(lines.Select(line => $"<p>{WebUtility.HtmlEncode(line)}</p>"))
                + $"<p><a href=\"{WebUtility.HtmlEncode(url)}\">{WebUtility.HtmlEncode(isSigned ? S["Read and sign {0}", waiver].Value : S["Read and sign the proposal"].Value)}</a></p>",
            Values = new Dictionary<string, string>
            {
                ["SignerName"] = name,
                ["Number"] = estimate.Number,
                ["ExpiryDate"] = expiry,
                ["WaitingFor"] = isSigned ? waiver : null,
                ["ViewUrl"] = url,
            },
        };
    }
}
