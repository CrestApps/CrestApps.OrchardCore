using System.Security.Claims;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Finds pay that went out without its taxes, or with other ones than the rules in effect now come to, and records what
/// the employer decides about it. Nothing is corrected by itself.
/// </summary>
public interface IMissingTaxService
{
    /// <summary>
    /// Works out the taxes of an employer's final statements again, with the income tax rules in effect now.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="from">The first pay date.</param>
    /// <param name="to">The last pay date.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The statements that differ, by pay date and person. Imported history is never checked.</returns>
    Task<IReadOnlyList<PayTaxCheck>> FindAsync(Employer employer, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>
    /// Does what the employer chose: adds the tax adjustments to an open pay run, or to a correction run it opens, which
    /// then has to be calculated; or leaves the pay as it is. The choice is kept in the employer's reviews.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="correction">What to do.</param>
    /// <param name="user">Who decided.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The run and what went wrong; nothing is changed when something did.</returns>
    Task<PayRunResult> DecideAsync(Employer employer, PayTaxCorrection correction, ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a review for each employer with final pay that a tax rule applies to.
    /// </summary>
    /// <param name="rule">The rule that was added or changed.</param>
    /// <param name="added">Whether it was added.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The employers' ids; empty when the rule applies to no pay that went out.</returns>
    Task<IReadOnlyList<string>> OpenReviewsAsync(IncomeTaxRule rule, bool added, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the reviews of employers, newest first.
    /// </summary>
    /// <param name="employerIds">The employers.</param>
    /// <param name="openOnly">Whether only the ones with something left to decide.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The reviews.</returns>
    Task<IReadOnlyList<PayTaxReview>> ListReviewsAsync(IReadOnlyCollection<string> employerIds, bool openOnly, CancellationToken cancellationToken = default);

    /// <summary>
    /// Closes a review the employer has looked at.
    /// </summary>
    /// <param name="review">The review.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task CloseReviewAsync(PayTaxReview review, CancellationToken cancellationToken = default);
}
