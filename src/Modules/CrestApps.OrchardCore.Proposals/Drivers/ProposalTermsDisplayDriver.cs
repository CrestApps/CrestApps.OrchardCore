using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Proposals.Services;
using CrestApps.OrchardCore.Proposals.ViewModels;
using CrestApps.OrchardCore.Signatures;
using CrestApps.OrchardCore.Signatures.Core.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Proposals.Drivers;

/// <summary>
/// The signature and the agreement of a proposal, in the editor of a draft estimate.
/// </summary>
internal sealed class ProposalTermsDisplayDriver : DisplayDriver<Estimate>
{
    private const decimal MaxHours = 100_000m;

    private const string FieldPrefix = nameof(ProposalTerms);

    private static readonly LocalizationSource _signatureSource = LocalizationSource.Create<ProposalTermsDisplayDriver>("Online signature");
    private static readonly LocalizationSource _agreementSource = LocalizationSource.Create<ProposalTermsDisplayDriver>("Agreement");

    private readonly IAgreementTypeManager _types;
    private readonly IAgreementManager _agreements;
    private readonly ProposalSenderAccess _access;
    internal readonly IStringLocalizer S;

    public ProposalTermsDisplayDriver(
        IAgreementTypeManager types,
        IAgreementManager agreements,
        ProposalSenderAccess access,
        IStringLocalizer<ProposalTermsDisplayDriver> stringLocalizer)
    {
        _types = types;
        _agreements = agreements;
        _access = access;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(Estimate estimate, BuildEditorContext context)
    {
        var terms = estimate.GetProposalTerms() ?? new ProposalTerms();

        return Combine(
            Initialize<ProposalTermsViewModel>("ProposalSignature_Edit", model =>
            {
                Fill(model, terms);
                model.MergeFields = ProposalMergeFields.Names;
            }).Location(l => l.Zone("Content", "10").Card(_signatureSource, "100")),
            Initialize<ProposalTermsViewModel>("ProposalAgreement_Edit", async model =>
            {
                Fill(model, terms);
                model.CanWriteTerms = await _access.CanWriteTermsAsync();
                model.CanIssueInvoices = await _access.CanIssueInvoicesAsync();
                model.Types = [.. (await _types.GetAllAsync()).OrderBy(type => type.Name, StringComparer.CurrentCulture).Select(type => new SelectListItem(type.Name, type.ItemId))];

                if (model.RenewsAgreementId is not null && await _agreements.FindByIdAsync(model.RenewsAgreementId) is { } renewed)
                {
                    model.RenewsAgreement = S["{0} - {1}", renewed.Number, renewed.Name];
                }
            }).Location(l => l.Zone("Content", "11").Card(_agreementSource, "110")));
    }

    public override async Task<IDisplayResult> UpdateAsync(Estimate estimate, UpdateEditorContext context)
    {
        var terms = estimate.GetProposalTerms();
        var isProposal = terms is not null;
        var startBefore = terms?.StartDate;

        terms ??= new ProposalTerms();

        // Fields that aren't posted, such as those the user may not change, stay as they are.
        var model = new ProposalTermsViewModel();
        Fill(model, terms);

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // A person decides what it says from here on, so the site no longer sends it by itself.
        terms.IsMadeByPolicy = false;

        terms.RequiresSignature = model.RequiresSignature;
        terms.SignerParty = PartyRef.TryParse(model.SignerParty, out var party) ? party : default;
        terms.SignerName = SignerNames.Clean(model.SignerName);
        terms.SignerEmail = string.IsNullOrWhiteSpace(model.SignerEmail) ? null : model.SignerEmail.Trim();

        if (await _access.CanWriteTermsAsync())
        {
            await SetAgreementAsync(terms, model, context);
        }

        if (await _access.CanIssueInvoicesAsync())
        {
            terms.CollectionMode = model.CollectionMode is { } mode && !Enum.IsDefined(mode) ? null : model.CollectionMode;
            terms.IssueFirstInvoice = model.IssueFirstInvoice;
        }

        // Said where they type it; the sending asks again, whoever typed it.
        if (terms.RequiresSignature
            && terms.StartDate != startBefore
            && !await _access.CanIssueInvoicesAsync()
            && await _access.ChargesThePastAsync((await _access.GetCollectionModeAsync(terms)).Mode, terms.StartDate))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(ProposalTermsViewModel.StartDate), _access.PastStart);
        }

        terms.DeductPrepayments = model.DeductPrepayments;

        if (terms.RequiresSignature)
        {
            CheckSigner(terms, context);
        }

        if (terms.RequiresSignature || isProposal)
        {
            estimate.Put(terms);
        }

        return Edit(estimate, context);
    }

    private void CheckSigner(ProposalTerms terms, UpdateEditorContext context)
    {
        if (terms.SignerName is { } name && (name.Length > SignaturesConstants.MaxNameLength || !SignerNames.IsValid(name)))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(ProposalTermsViewModel.SignerName), S["Enter the signer's full name, without symbols."]);
        }

        if (terms.SignerEmail is { } email && (email.Length > 254 || !System.Net.Mail.MailAddress.TryCreate(email, out _)))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(ProposalTermsViewModel.SignerEmail), S["Enter a valid e-mail address."]);
        }
    }

    private async Task SetAgreementAsync(ProposalTerms terms, ProposalTermsViewModel model, UpdateEditorContext context)
    {
        void Fail(string field, string message)
            => context.Updater.ModelState.AddModelError(Prefix, field, message);

        if (!string.IsNullOrEmpty(model.AgreementTypeId) && await _types.FindByIdAsync(model.AgreementTypeId) is null)
        {
            Fail(nameof(model.AgreementTypeId), S["This agreement type doesn't exist any more. Choose another."]);
        }

        if (model.TermMonths is < 1 or > ProposalsConstants.MaxTermMonths)
        {
            Fail(nameof(model.TermMonths), S["Enter a number of months from 1 to {0}.", ProposalsConstants.MaxTermMonths]);
        }

        if (model.RenewalTermMonths is < 1 or > AgreementsConstants.MaxRenewalMonths)
        {
            Fail(nameof(model.RenewalTermMonths), S["Enter a number of months from 1 to {0}.", AgreementsConstants.MaxRenewalMonths]);
        }

        if (model.IncludedHours is < 0m or > MaxHours)
        {
            Fail(nameof(model.IncludedHours), S["Enter the hours as a number from 0 to {0}.", MaxHours]);
        }

        if (model.OverageRate is < 0m)
        {
            Fail(nameof(model.OverageRate), S["A price can't be below zero."]);
        }

        if (model.RenewalUpliftPercent is { } uplift && Math.Abs(uplift) > AgreementsConstants.MaxUpliftPercent)
        {
            Fail(nameof(model.RenewalUpliftPercent), S["Enter a percentage from -{0} to {0}.", AgreementsConstants.MaxUpliftPercent]);
        }

        if (!Enum.IsDefined(model.IncludedHoursPeriod))
        {
            Fail(nameof(model.IncludedHoursPeriod), S["Choose the period of the hours."]);
        }

        terms.AgreementTypeId = string.IsNullOrWhiteSpace(model.AgreementTypeId) ? null : model.AgreementTypeId;
        terms.AgreementName = string.IsNullOrWhiteSpace(model.AgreementName) ? null : model.AgreementName.Trim();
        terms.StartDate = model.StartDate;
        terms.TermMonths = model.RunsUntilCanceled ? null : model.TermMonths;
        terms.RunsUntilCanceled = model.RunsUntilCanceled;
        terms.IncludedHours = model.IncludedHours;
        terms.IncludedHoursPeriod = model.IncludedHoursPeriod;
        terms.OverageRate = model.OverageRate;
        terms.Renewal = model.Renewal is { } renewal && !Enum.IsDefined(renewal) ? null : model.Renewal;
        terms.RenewalUpliftPercent = model.RenewalUpliftPercent;
        terms.RenewalTermMonths = model.RenewalTermMonths;
    }

    private static void Fill(ProposalTermsViewModel model, ProposalTerms terms)
    {
        model.RequiresSignature = terms.RequiresSignature;
        model.SignerParty = terms.SignerParty.IsEmpty ? null : terms.SignerParty.ToString();
        model.SignerName = terms.SignerName;
        model.SignerEmail = terms.SignerEmail;
        model.AgreementTypeId = terms.AgreementTypeId;
        model.AgreementName = terms.AgreementName;
        model.StartDate = terms.StartDate;
        model.TermMonths = terms.TermMonths;
        model.RunsUntilCanceled = terms.RunsUntilCanceled;
        model.IncludedHours = terms.IncludedHours;
        model.IncludedHoursPeriod = terms.IncludedHoursPeriod;
        model.OverageRate = terms.OverageRate;
        model.Renewal = terms.Renewal;
        model.RenewalUpliftPercent = terms.RenewalUpliftPercent;
        model.RenewalTermMonths = terms.RenewalTermMonths;
        model.CollectionMode = terms.CollectionMode;
        model.DeductPrepayments = terms.DeductPrepayments;
        model.IssueFirstInvoice = terms.IssueFirstInvoice;
        model.RenewsAgreementId = terms.RenewsAgreementId;
    }

    // Other drivers of an estimate have fields of their own.
    protected override void BuildPrefix(Estimate model, string htmlFieldPrefix)
        => Prefix = string.IsNullOrEmpty(htmlFieldPrefix) ? FieldPrefix : $"{htmlFieldPrefix}.{FieldPrefix}";
}
