using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Proposals.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Proposals.ViewModels;

/// <summary>
/// The terms of a proposal in the editor of an estimate.
/// </summary>
public class ProposalTermsViewModel
{
    /// <summary>
    /// Whether the client signs it online.
    /// </summary>
    public bool RequiresSignature { get; set; }

    /// <summary>
    /// The party that signs, as <c>kind:id</c>.
    /// </summary>
    public string SignerParty { get; set; }

    /// <summary>
    /// The full name of the signer.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// The e-mail address of the signer.
    /// </summary>
    public string SignerEmail { get; set; }

    /// <summary>
    /// The agreement type.
    /// </summary>
    public string AgreementTypeId { get; set; }

    /// <summary>
    /// The name of the agreement.
    /// </summary>
    public string AgreementName { get; set; }

    /// <summary>
    /// The first day.
    /// </summary>
    public DateOnly? StartDate { get; set; }

    /// <summary>
    /// How many months it runs.
    /// </summary>
    public int? TermMonths { get; set; }

    /// <summary>
    /// Whether it has no end.
    /// </summary>
    public bool RunsUntilCanceled { get; set; }

    /// <summary>
    /// The hours it includes.
    /// </summary>
    public decimal? IncludedHours { get; set; }

    /// <summary>
    /// The period the hours are for.
    /// </summary>
    public EntitlementPeriod IncludedHoursPeriod { get; set; }

    /// <summary>
    /// What an hour past them costs.
    /// </summary>
    public decimal? OverageRate { get; set; }

    /// <summary>
    /// What happens at the end of the term.
    /// </summary>
    public ProposalRenewal? Renewal { get; set; }

    /// <summary>
    /// How much the recurring prices rise at a renewal, in percent.
    /// </summary>
    public decimal? RenewalUpliftPercent { get; set; }

    /// <summary>
    /// How many months a renewal runs.
    /// </summary>
    public int? RenewalTermMonths { get; set; }

    /// <summary>
    /// How it is collected.
    /// </summary>
    public AgreementCollectionMode? CollectionMode { get; set; }

    /// <summary>
    /// Whether paid prepayments are taken off the first invoice.
    /// </summary>
    public bool DeductPrepayments { get; set; }

    /// <summary>
    /// Whether the first invoice is issued by itself.
    /// </summary>
    public bool IssueFirstInvoice { get; set; }

    /// <summary>
    /// The agreement it renews.
    /// </summary>
    [BindNever]
    public string RenewsAgreementId { get; set; }

    /// <summary>
    /// The number and name of the agreement it renews.
    /// </summary>
    [BindNever]
    public string RenewsAgreement { get; set; }

    /// <summary>
    /// The agreement types to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Types { get; set; } = [];

    /// <summary>
    /// The merge fields the terms can use.
    /// </summary>
    [BindNever]
    public IReadOnlyList<string> MergeFields { get; set; } = [];

    /// <summary>
    /// Whether the user may set the terms of an agreement.
    /// </summary>
    [BindNever]
    public bool CanWriteTerms { get; set; }

    /// <summary>
    /// Whether the user may set how the client is charged.
    /// </summary>
    [BindNever]
    public bool CanIssueInvoices { get; set; }
}
