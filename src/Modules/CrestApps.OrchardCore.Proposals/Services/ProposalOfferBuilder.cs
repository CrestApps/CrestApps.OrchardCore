using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Signatures;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Freezes the offer of a proposal when it is sent: the whole agreement, the deducted prepayments, the terms with their
/// merge fields filled in and the document to sign. What can't be agreed as it stands stops the proposal.
/// </summary>
internal sealed class ProposalOfferBuilder
{
    private readonly IAgreementTypeService _types;
    private readonly IAgreementManager _agreements;
    private readonly IAgreementRenewalService _renewals;
    private readonly IAgreementBillingForecaster _forecaster;
    private readonly IInvoicePrepaymentService _prepayments;
    private readonly IInvoiceDocumentBuilder _documents;
    private readonly IEstimateStore _estimates;
    private readonly IPartyDirectory _parties;
    private readonly ICatalog<WaiverDocument> _waivers;
    private readonly ProposalSenderAccess _access;
    private readonly ProposalTermsRenderer _terms;
    private readonly IEnumerable<IAgreementPartDescriber> _parts;
    private readonly AgreementPersonalDataEraser _eraser;
    private readonly ProposalSummary _summary;
    private readonly ProposalDocumentWriter _writer;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    internal readonly IStringLocalizer S;

    public ProposalOfferBuilder(
        IAgreementTypeService types,
        IAgreementManager agreements,
        IAgreementRenewalService renewals,
        IAgreementBillingForecaster forecaster,
        IInvoicePrepaymentService prepayments,
        IInvoiceDocumentBuilder documents,
        IEstimateStore estimates,
        IPartyDirectory parties,
        ICatalog<WaiverDocument> waivers,
        ProposalSenderAccess access,
        ProposalTermsRenderer terms,
        IEnumerable<IAgreementPartDescriber> parts,
        AgreementPersonalDataEraser eraser,
        ProposalSummary summary,
        ProposalDocumentWriter writer,
        ISiteService siteService,
        IClock clock,
        IStringLocalizer<ProposalOfferBuilder> stringLocalizer)
    {
        _types = types;
        _agreements = agreements;
        _renewals = renewals;
        _forecaster = forecaster;
        _prepayments = prepayments;
        _documents = documents;
        _estimates = estimates;
        _parties = parties;
        _waivers = waivers;
        _access = access;
        _terms = terms;
        _parts = parts;
        _eraser = eraser;
        _summary = summary;
        _writer = writer;
        _siteService = siteService;
        _clock = clock;
        S = stringLocalizer;
    }

    // How far ahead the amounts of an agreement without an end are worked out.
    private const int OpenEndedMonths = 24;

    private const int PageSize = 200;

    /// <summary>
    /// Freezes the offer onto an estimate that is being sent. The estimate has its number and dates already.
    /// </summary>
    /// <returns>What stops it, or nothing.</returns>
    public async Task<IReadOnlyList<string>> FreezeAsync(Estimate estimate, ProposalTerms terms, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        ArgumentNullException.ThrowIfNull(terms);

        var errors = new List<string>();
        var offer = new ProposalOffer
        {
            FrozenUtc = _clock.UtcNow,
            SentByUserId = _access.UserId,
            Signer = await GetSignerAsync(estimate, terms, cancellationToken),
            RenewsAgreementId = string.IsNullOrWhiteSpace(terms.RenewsAgreementId) ? null : terms.RenewsAgreementId,
            TermsTemplate = estimate.Terms,
        };

        if (string.IsNullOrEmpty(offer.Signer.Name) || !SignerNames.IsValid(offer.Signer.Name))
        {
            errors.Add(S["Say who signs the proposal: enter the person's full name."]);
        }

        if (estimate.ExpiryDate is { } expiry && expiry < await SiteDates.GetTodayAsync(_siteService, _clock))
        {
            errors.Add(S["The date the proposal is valid until has passed. Choose a later one."]);
        }

        var waiverName = await SetWaiverAsync(estimate, offer, errors, cancellationToken);
        var section = FindAgreementSection(estimate, terms, errors);
        Agreement agreement = null;
        AgreementBillingForecast forecast = null;
        var (mode, usualMode) = (AgreementCollectionMode.Manual, AgreementCollectionMode.Manual);

        if (section is not null)
        {
            (mode, usualMode) = await _access.GetCollectionModeAsync(terms, cancellationToken);
            agreement = await BuildAgreementAsync(estimate, terms, offer, section, mode, errors, cancellationToken);

            if (agreement is not null && errors.Count == 0)
            {
                forecast = await SetChargesAsync(estimate, agreement, offer, section, errors, cancellationToken);
            }
        }

        errors.AddRange(await _access.CheckAsync(terms, section is not null, mode, usualMode, offer.StartDate));

        if (errors.Count > 0)
        {
            return errors;
        }

        if (await SetFirstInvoiceAsync(estimate, terms, offer, cancellationToken) is { } depositError)
        {
            return [depositError];
        }

        var (text, error) = await _terms.RenderAsync(estimate, offer, agreement);

        if (error is not null)
        {
            return [error];
        }

        estimate.Terms = text;
        estimate.RequiresSignature = true;
        estimate.RecipientEmail = offer.Signer.Email;

        if (agreement is not null)
        {
            offer.Summary = _summary.Describe(agreement, offer, forecast, await SiteDates.GetTodayAsync(_siteService, _clock), mode, waiverName, await DescribePartsAsync(agreement, cancellationToken));
            offer.AgreementPersonalPaths = [.. _eraser.FindPersonalPaths(ProposalAgreements.ReadFrozen(offer), offer.Signer.Name, offer.Signer.Email)];
        }
        else if (waiverName is not null)
        {
            offer.Summary = [S["{0} applies as well", waiverName]];
        }

        if (offer.FirstInvoiceTotal is { } first)
        {
            offer.Summary.Add(estimate.OnAcceptance == EstimateConversion.Deposit
                ? S["You are invoiced a deposit of {0} once you sign", ProposalSummary.Money(first, estimate.Currency)]
                : S["You are invoiced {0} once you sign", ProposalSummary.Money(first, estimate.Currency)]);
        }

        ProposalFingerprint.Seal(estimate, offer);
        offer.DocumentHtml = _writer.Write(await _documents.BuildAsync(estimate, cancellationToken), offer.Summary, offer.Fingerprint);

        if (offer.DocumentHtml.Length > SignaturesConstants.MaxDocumentLength)
        {
            return [S["The proposal is too long to be signed online."]];
        }

        estimate.Put(offer);

        return [];
    }

    private async Task<List<string>> DescribePartsAsync(Agreement agreement, CancellationToken cancellationToken)
    {
        var lines = new List<string>();

        foreach (var part in _parts.Where(part => agreement.Properties?.ContainsKey(part.PartName) == true))
        {
            lines.AddRange(await part.DescribeTermsAsync(agreement, cancellationToken) ?? []);
        }

        return lines;
    }

    private async Task<ProposalSigner> GetSignerAsync(Estimate estimate, ProposalTerms terms, CancellationToken cancellationToken)
    {
        var known = terms.SignerParty.IsEmpty ? null : await _parties.GetContactInfoAsync(terms.SignerParty, cancellationToken);
        var contact = estimate.BillTo?.Contact;

        // The estimate's contact is a person only when no other one is chosen. Its name may be the company's, which is why
        // the name can be typed.
        return new ProposalSigner
        {
            Name = SignerNames.Clean(First(terms.SignerName, known?.Name, terms.SignerParty.IsEmpty ? contact?.Name : null)),
            Email = First(terms.SignerEmail, known?.Email, terms.SignerParty.IsEmpty ? contact?.Email : null),
            Party = !terms.SignerParty.IsEmpty
                ? terms.SignerParty
                : estimate.BillTo?.Party is { IsEmpty: false, Kind: not PartyKinds.Account } person ? person : default,
        };
    }

    // The document the site asks every client to sign. Which version it is, and whether the client has signed it, is looked
    // at when they open the page: a new version may come out in between.
    private async Task<string> SetWaiverAsync(Estimate estimate, ProposalOffer offer, List<string> errors, CancellationToken cancellationToken)
    {
        var settings = await _siteService.GetSettingsAsync<ProposalSettings>();

        if (string.IsNullOrEmpty(settings.MasterAgreementDocumentId))
        {
            return null;
        }

        if (await _waivers.FindByIdAsync(settings.MasterAgreementDocumentId, cancellationToken) is not { } document || !document.CanBeSigned())
        {
            errors.Add(S["The master agreement chosen in the proposal settings can't be signed now. Publish it, or choose another."]);

            return null;
        }

        if (estimate.BillTo?.Party is not { IsEmpty: false })
        {
            errors.Add(S["Choose who the proposal is prepared for. {0} is signed for a client on record.", document.Name]);

            return null;
        }

        if (estimate.BillTo.Party.Kind == PartyKinds.Account && !document.AllowSigningOnBehalf)
        {
            errors.Add(S["{0} can't be signed by a person for a business account. Allow signing for someone else on that document.", document.Name]);

            return null;
        }

        offer.WaiverDocumentId = document.ItemId;

        return document.Name;
    }

    private EstimateSection FindAgreementSection(Estimate estimate, ProposalTerms terms, List<string> errors)
    {
        var sections = EstimateSections.Of(estimate);
        var recurring = sections.Where(section => section.Lines.Any(EstimateSections.IsRecurring)).ToList();

        if (recurring.Count > 1)
        {
            errors.Add(S["A proposal makes one agreement. Put its recurring lines in one section."]);

            return null;
        }

        if (recurring.Count == 1)
        {
            return recurring[0];
        }

        // Hours sold once, such as a prepaid block, make an agreement as well.
        if (string.IsNullOrEmpty(terms.AgreementTypeId) && string.IsNullOrEmpty(terms.RenewsAgreementId))
        {
            return null;
        }

        return sections.FirstOrDefault(section => section.Lines.Any(line => line.HasAmount));
    }

    private async Task<Agreement> BuildAgreementAsync(
        Estimate estimate,
        ProposalTerms terms,
        ProposalOffer offer,
        EstimateSection section,
        AgreementCollectionMode mode,
        List<string> errors,
        CancellationToken cancellationToken)
    {
        if (estimate.BillTo?.Party is not { IsEmpty: false, Kind: PartyKinds.Account } account)
        {
            errors.Add(S["An agreement is made with an account. Choose one in 'Prepared for'."]);

            return null;
        }

        // Agreements are invoiced by this setting, so the prices would mean something else on the invoices.
        if (estimate.PricesIncludeTax != (await _siteService.GetSettingsAsync<InvoicingSettings>()).PricesIncludeTax)
        {
            errors.Add(S["The prices of the agreement would be invoiced with the tax setting of the site, which isn't that of this proposal. Change one of them."]);

            return null;
        }

        var agreement = await StartAgreementAsync(terms, offer, errors, cancellationToken);

        if (agreement is null)
        {
            return null;
        }

        if (section.ConversionTarget is not null)
        {
            errors.Add(S["The section of the agreement can't be turned into something else as well. Clear what it becomes."]);

            return null;
        }

        if (offer.RenewsAgreementId is not null && !string.Equals(agreement.AccountId, account.Id, StringComparison.Ordinal))
        {
            errors.Add(S["A renewal is for the account of the agreement it renews."]);

            return null;
        }

        var lines = section.Lines.Where(EstimateSections.IsRecurring).ToList();
        var additions = ProposalAgreements.ToAdditions(lines, agreement.Additions);

        for (var i = 0; i < lines.Count; i++)
        {
            var isCounted = !string.IsNullOrEmpty(additions[i].QuantitySource);

            lines[i].EstimateOptions.Recurrence.IsCounted = isCounted;

            if (!isCounted && lines[i].Quantity <= 0m)
            {
                errors.Add(S["Enter how many of \"{0}\" are billed each period.", lines[i].Name]);
            }
            else if (isCounted && lines[i].DiscountAmount is not null)
            {
                errors.Add(S["\"{0}\" is counted for each period, so a discount of a fixed amount can't be worked out for it. Lower its price, or take a percentage off.", lines[i].Name]);
            }
            else if (!ProposalAgreements.ComesTo(additions[i], lines[i], estimate.Currency))
            {
                errors.Add(S["\"{0}\" can't be billed each period at exactly the amount shown. Change its quantity or its discount.", lines[i].Name]);
            }

            if (lines[i].EstimateOptions?.Recurrence?.TermMonths is > 0 and var months)
            {
                offer.LineMonths[additions[i].Id] = months;
            }
        }

        agreement.Name = First(terms.AgreementName, agreement.Name, section.Title, estimate.Reference) ?? S["Agreement from proposal {0}", estimate.Number].Value;
        agreement.AccountId = account.Id;
        agreement.Currency = estimate.Currency;
        agreement.Status = AgreementStatus.Draft;
        // Only what the client is shown: a recurring line of the type that isn't in the proposal isn't agreed.
        agreement.Additions = additions;
        agreement.Milestones = [];

        ApplyTerms(agreement, terms, offer);
        agreement.Put(new AgreementBillingTerms { CollectionMode = mode, CollectionAccountId = agreement.AccountId });

        offer.SectionId = section.Id;
        offer.AgreementId = agreement.ItemId;
        offer.AgreementJson = ProposalAgreements.Write(agreement);

        // As it will be made, on the day it would be if the client signed today. A renewal is checked as the one it is.
        var today = await SiteDates.GetTodayAsync(_siteService, _clock);
        var validation = await _agreements.ValidateAsync(ProposalAgreements.Read(offer, today, null), cancellationToken);

        errors.AddRange(validation.Errors.Select(error => error.ErrorMessage));

        // A line can't outlive its agreement.
        foreach (var addition in ProposalAgreements.Read(offer, today, null).Additions)
        {
            if (offer.LineMonths.ContainsKey(addition.Id) && ProposalAgreements.Read(offer, today, null).EndDate is { } end && addition.End > end)
            {
                errors.Add(S["\"{0}\" runs longer than the agreement.", addition.Description]);
            }
        }

        return agreement;
    }

    // What the agreement will be invoiced at, asked of its billing, becomes what the client is shown: the amounts and taxes of
    // the recurring lines, and the first and last charge of each. How each line is taxed is agreed with it.
    private async Task<AgreementBillingForecast> SetChargesAsync(Estimate estimate, Agreement agreement, ProposalOffer offer, EstimateSection section, List<string> errors, CancellationToken cancellationToken)
    {
        var asked = ProposalAgreements.Read(offer, await SiteDates.GetTodayAsync(_siteService, _clock), null);
        var forecast = await _forecaster.ForecastAsync(asked, asked.EndDate ?? asked.StartDate.AddMonths(OpenEndedMonths).AddDays(-1), cancellationToken);

        if (forecast.Problems.Count > 0)
        {
            errors.AddRange(forecast.Problems);

            return forecast;
        }

        // The additions were made of these lines, in this order.
        var lines = section.Lines.Where(EstimateSections.IsRecurring).ToList();

        for (var i = 0; i < lines.Count; i++)
        {
            var (line, addition) = (lines[i], agreement.Additions[i]);
            var billed = forecast.WholePeriods[addition.Id];

            line.Quantity = addition.Quantity = billed.Quantity;
            line.TaxCategoryCode = addition.TaxCategoryCode = billed.TaxCategoryCode;
            line.TaxTreatment = addition.TaxTreatment = billed.TaxTreatment;
            line.TaxTreatmentReason = addition.TaxTreatmentReason = billed.TaxTreatmentReason;
            (line.Taxes, line.Net, line.DocumentDiscount, line.TaxAmount, line.Total) = (billed.Taxes, billed.Net, billed.DocumentDiscount, billed.TaxAmount, billed.Total);

            var charges = forecast.Charges.Where(charge => string.Equals(charge.AdditionId, addition.Id, StringComparison.Ordinal)).ToList();

            offer.Charges.Add(new ProposalCharge
            {
                LineId = addition.Id,
                Count = charges.Count,
                First = charges.Count > 0 ? charges[0].Total : 0m,
                Last = charges.Count > 0 ? charges[^1].Total : 0m,
                Net = asked.EndDate is null ? null : charges.Sum(charge => charge.Net),
                Tax = asked.EndDate is null ? null : charges.Sum(charge => charge.Tax),
                Total = asked.EndDate is null ? null : charges.Sum(charge => charge.Total),
            });
        }

        estimate.RecurringTotals = [.. lines.GroupBy(EstimateCalculation.FrequencyOf).OrderBy(group => group.Key).Select(group => new EstimateRecurringTotal
        {
            Frequency = group.Key,
            Subtotal = group.Sum(line => line.Net),
            TaxTotal = group.Sum(line => line.TaxAmount),
            Total = group.Sum(line => line.Total),
        })];
        estimate.MonthlyRecurringTotal = CurrencyScale.Round(estimate.RecurringTotals.Sum(total => total.Total / EstimateSections.MonthsOf(total.Frequency)), estimate.Currency);
        offer.AgreementJson = ProposalAgreements.Write(agreement);

        return forecast;
    }

    private async Task<Agreement> StartAgreementAsync(ProposalTerms terms, ProposalOffer offer, List<string> errors, CancellationToken cancellationToken)
    {
        if (offer.RenewsAgreementId is not null)
        {
            var prepared = await _renewals.PrepareRenewalAsync(offer.RenewsAgreementId, cancellationToken: cancellationToken);

            if (!prepared.Succeeded || prepared.Created is null)
            {
                errors.AddRange(prepared.Errors);

                return null;
            }

            offer.StartDate = prepared.Created.StartDate;
            offer.TermMonths = terms.TermMonths;
            offer.EndDate = terms.TermMonths is null && !terms.RunsUntilCanceled ? prepared.Created.EndDate : null;

            return prepared.Created;
        }

        Agreement agreement;

        if (string.IsNullOrEmpty(terms.AgreementTypeId))
        {
            agreement = await _agreements.NewAsync(cancellationToken: cancellationToken);
            agreement.Kind = AgreementKinds.RecurringService;
            offer.TermMonths = terms.RunsUntilCanceled ? null : terms.TermMonths;
        }
        else
        {
            agreement = await _types.NewFromTypeAsync(terms.AgreementTypeId, cancellationToken);

            if (agreement is null)
            {
                errors.Add(S["The agreement type doesn't exist any more. Choose another."]);

                return null;
            }

            offer.TermMonths = terms.RunsUntilCanceled ? null : terms.TermMonths ?? MonthsOf(agreement);
        }

        offer.StartDate = terms.StartDate;

        return agreement;
    }

    private void ApplyTerms(Agreement agreement, ProposalTerms terms, ProposalOffer offer)
    {
        agreement.Entitlements ??= [];

        if (terms.IncludedHours is { } included)
        {
            var hours = agreement.Entitlements.Find(entitlement => entitlement.Kind == EntitlementKind.Hours);

            if (included <= 0m)
            {
                agreement.Entitlements.RemoveAll(entitlement => entitlement.Kind == EntitlementKind.Hours);
            }
            else
            {
                if (hours is null)
                {
                    hours = new AgreementEntitlement
                    {
                        Id = Guid.NewGuid().ToString("n")[..12],
                        Name = S["Included hours"],
                        Kind = EntitlementKind.Hours,
                    };
                    agreement.Entitlements.Add(hours);
                }

                hours.Amount = included * 60m;
                hours.Period = terms.IncludedHoursPeriod;
            }

            // The older way to cover hours would count them twice.
            agreement.Hours ??= new AgreementHours();
            agreement.Hours.Kind = AgreementHoursKind.None;
        }

        if (terms.OverageRate is { } rate)
        {
            foreach (var hours in agreement.Entitlements.Where(entitlement => entitlement.Kind == EntitlementKind.Hours))
            {
                hours.OverageRate = rate;
            }
        }

        agreement.RenewalPolicy ??= new AgreementRenewalPolicy();

        if (terms.Renewal is { } renewal)
        {
            agreement.RenewalPolicy.AutoRenew = renewal == ProposalRenewal.Automatic;
            agreement.RenewalPolicy.ByProposal = renewal == ProposalRenewal.ByProposal;
        }

        agreement.RenewalPolicy.UpliftPercent = terms.RenewalUpliftPercent ?? agreement.RenewalPolicy.UpliftPercent;
        agreement.RenewalPolicy.TermMonths = terms.RenewalTermMonths ?? agreement.RenewalPolicy.TermMonths;

        // One that has no end has nothing to renew.
        if (offer.TermMonths is null && offer.EndDate is null)
        {
            agreement.RenewalPolicy.AutoRenew = false;
            agreement.RenewalPolicy.ByProposal = false;
        }
    }

    // Says why the first invoice could never be made: after the client signs it is too late to find out.
    private async Task<string> SetFirstInvoiceAsync(Estimate estimate, ProposalTerms terms, ProposalOffer offer, CancellationToken cancellationToken)
    {
        estimate.PrepaymentCredits = [];

        if (!EstimateSections.OneTimeLines(estimate).Any(line => line.HasAmount))
        {
            estimate.OnAcceptance = EstimateConversion.None;

            return null;
        }

        var total = estimate.Totals?.Total ?? 0m;

        // Accepting is what makes the first invoice.
        if (estimate.OnAcceptance == EstimateConversion.None)
        {
            estimate.OnAcceptance = EstimateConversion.Full;
        }

        offer.IssueFirstInvoice = terms.IssueFirstInvoice;

        if (estimate.OnAcceptance == EstimateConversion.Deposit)
        {
            // What was paid before is deducted from the final invoice then, which staff make once the work is done.
            offer.FirstInvoiceTotal = estimate.DepositAmount is > 0m and var deposit
                ? deposit
                : Math.Round(total * (estimate.DepositPercent ?? 0m) / 100m, 2, MidpointRounding.AwayFromZero);

            return offer.FirstInvoiceTotal > 0m ? null : S["Say how much the deposit is, or choose what accepting does without one."].Value;
        }

        if (terms.DeductPrepayments && estimate.BillTo?.Party is { IsEmpty: false } party)
        {
            var promised = await ListPromisedAsync(estimate, party, cancellationToken);
            var left = total;

            foreach (var prepayment in await _prepayments.ListAvailableAsync(party, estimate.Currency, cancellationToken))
            {
                var amount = Math.Min(prepayment.AmountPaid, left);

                if (amount <= 0m)
                {
                    break;
                }

                if (promised.Contains(prepayment.ItemId))
                {
                    continue;
                }

                estimate.PrepaymentCredits.Add(new EstimatePrepaymentCredit
                {
                    InvoiceId = prepayment.ItemId,
                    InvoiceNumber = prepayment.Number,
                    Amount = amount,
                });
                left -= amount;
            }

            total = left;
        }

        offer.FirstInvoiceTotal = total;

        return null;
    }

    // The prepayments another proposal deducts already, one the client can still sign or one that is accepted and not
    // converted yet: one payment isn't promised twice.
    private async Task<HashSet<string>> ListPromisedAsync(Estimate estimate, PartyRef party, CancellationToken cancellationToken)
    {
        var promised = new HashSet<string>(StringComparer.Ordinal);

        foreach (var status in new[] { EstimateStatus.Sent, EstimateStatus.Accepted })
        {
            for (var page = 1; ; page++)
            {
                var entries = ((await _estimates.PageAsync(page, PageSize, new EstimateQuery { BillTo = [party], Status = status }, cancellationToken)).Entries ?? []).ToList();

                promised.UnionWith(entries
                    .Where(other => !string.Equals(other.ItemId, estimate.ItemId, StringComparison.Ordinal) && other.GetProposalConversion() is not { ConvertedUtc: not null })
                    .SelectMany(other => other.PrepaymentCredits ?? [])
                    .Select(credit => credit.InvoiceId));

                if (entries.Count < PageSize)
                {
                    break;
                }
            }
        }

        return promised;
    }

    // The type's term: it is kept as days on the new agreement, which are known only once the client signs.
    private static int? MonthsOf(Agreement agreement)
    {
        if (agreement.EndDate is not { } end)
        {
            return null;
        }

        for (var months = 1; months <= ProposalsConstants.MaxTermMonths; months++)
        {
            if (agreement.StartDate.AddMonths(months).AddDays(-1) == end)
            {
                return months;
            }
        }

        return null;
    }

    private static string First(params string[] values)
        => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim();
}
