using CrestApps.OrchardCore.Agreements.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Agreements.ViewModels;

/// <summary>
/// How an agreement, or an agreement made from a type, renews.
/// </summary>
public class AgreementRenewalViewModel
{
    /// <summary>Gets or sets whether the agreement renews on its own.</summary>
    public bool AutoRenew { get; set; }

    /// <summary>Gets or sets whether the agreement renews when the client signs a renewal proposal.</summary>
    public bool RenewByProposal { get; set; }

    /// <summary>Gets or sets the uplift on renewal, in percent.</summary>
    public decimal UpliftPercent { get; set; }

    /// <summary>Gets or sets how many months a renewal runs.</summary>
    public int? RenewalTermMonths { get; set; }

    /// <summary>Gets or sets whether renewing by a proposal is offered: a feature makes the proposals, or it is chosen already.</summary>
    [BindNever]
    public bool OffersRenewalByProposal { get; set; }

    /// <summary>
    /// Fills the fields from a policy.
    /// </summary>
    /// <param name="policy">The policy, or <see langword="null"/>.</param>
    /// <param name="options">The ways of renewing that features carry out.</param>
    public void Read(AgreementRenewalPolicy policy, AgreementRenewalOptions options)
    {
        AutoRenew = policy?.AutoRenew ?? false;
        RenewByProposal = policy?.ByProposal ?? false;
        UpliftPercent = policy?.UpliftPercent ?? 0;
        RenewalTermMonths = policy?.TermMonths;
        OffersRenewalByProposal = RenewByProposal || options?.ByProposal == true;
    }

    /// <summary>
    /// Gives the policy the fields say.
    /// </summary>
    /// <returns>The policy.</returns>
    public AgreementRenewalPolicy ToPolicy()
        => new()
        {
            AutoRenew = AutoRenew,
            ByProposal = RenewByProposal,
            UpliftPercent = UpliftPercent,
            TermMonths = RenewalTermMonths,
        };
}
