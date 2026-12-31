using System.Globalization;
using System.Security.Claims;
using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The reviews of taxes missing from pay that went out: what was decided about them, and the returns filed with that pay.
/// </summary>
public sealed class PayTaxReviews
{
    private readonly PayTaxReviewStore _store;
    private readonly IPayrollFilingManager _filings;
    private readonly IPayrollFilingService _filingService;
    private readonly EmployerStore _employers;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayTaxReviews"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="filings">The filings, to say which returns were filed with a pay.</param>
    /// <param name="filingService">The forms, for whose taxes they report.</param>
    /// <param name="employers">The employers a rule applies to.</param>
    /// <param name="clock">The clock.</param>
    public PayTaxReviews(PayTaxReviewStore store, IPayrollFilingManager filings, IPayrollFilingService filingService, EmployerStore employers, IClock clock)
    {
        _store = store;
        _filings = filings;
        _filingService = filingService;
        _employers = employers;
        _clock = clock;
    }

    /// <summary>
    /// Lists the employers registered for a rule's tax.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The employers.</returns>
    public async Task<IReadOnlyList<Employer>> ListEmployersOfAsync(IncomeTaxRule rule, CancellationToken cancellationToken = default)
        => [.. (await _employers.ListAsync(cancellationToken)).Where(employer => EmployerIncomeTaxPayerSource.IsRegisteredFor(employer, rule))];

    /// <summary>
    /// Lists the reviews of employers.
    /// </summary>
    /// <param name="employerIds">The employers, or <see langword="null"/> for every one.</param>
    /// <param name="openOnly">Whether only the open ones are listed.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The reviews.</returns>
    public Task<IReadOnlyList<PayTaxReview>> ListAsync(IReadOnlyCollection<string> employerIds, bool openOnly, CancellationToken cancellationToken = default)
        => _store.ListAsync(employerIds, openOnly, cancellationToken);

    /// <summary>
    /// Adds to each check what was decided to leave as it is, and the returns that were filed with the pay.
    /// </summary>
    /// <param name="employerId">The employer.</param>
    /// <param name="checks">The checks of the employer's pay.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The work.</returns>
    public async Task DescribeAsync(string employerId, List<PayTaxCheck> checks, CancellationToken cancellationToken)
    {
        if (checks.Count == 0)
        {
            return;
        }

        var reviews = await _store.ListAsync([employerId], openOnly: false, cancellationToken);
        var filed = (await _filings.ListByEmployersAsync([employerId], cancellationToken)).Where(filing => filing.Status == PayrollFilingStatus.Filed).ToList();
        var jurisdictions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var form in filed.Select(filing => filing.Form).Where(form => form is not null).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            jurisdictions[form] = (await _filingService.FindFormAsync(form, cancellationToken))?.Jurisdiction;
        }

        foreach (var check in checks)
        {
            var decision = reviews.SelectMany(review => review.Decisions).Where(candidate => candidate.StatementIds.Contains(check.StatementId)).MaxBy(candidate => candidate.Utc);

            // A rule changed since then asks again.
            if (decision?.Choice == PayTaxChoice.Leave
                && !reviews.Any(review => review.From <= check.PayDate && review.To >= check.PayDate && review.Causes.Any(cause => cause.Utc > decision.Utc)))
            {
                check.Left = decision;
            }

            check.FiledReturns = [.. filed.Where(filing => filing.Year == check.PayDate.Year
                && (filing.Quarter == 0 || filing.Quarter == ((check.PayDate.Month - 1) / 3) + 1)
                && filing.Form is not null
                && jurisdictions.GetValueOrDefault(filing.Form) is { } jurisdiction
                && check.Taxes.Any(tax => string.Equals(string.IsNullOrEmpty(tax.RemittedTo) ? tax.Jurisdiction : tax.RemittedTo, jurisdiction, StringComparison.OrdinalIgnoreCase)))];
        }
    }

    /// <summary>
    /// Starts a review, which isn't saved yet.
    /// </summary>
    /// <param name="employerId">The employer.</param>
    /// <param name="from">The first pay date it covers.</param>
    /// <param name="to">The last pay date it covers.</param>
    /// <returns>The review.</returns>
    public PayTaxReview New(string employerId, DateOnly from, DateOnly to)
        => new()
        {
            ItemId = UniqueId.GenerateId(),
            EmployerId = employerId,
            From = from,
            To = to,
            CreatedUtc = _clock.UtcNow,
        };

    /// <summary>
    /// Saves a review.
    /// </summary>
    /// <param name="review">The review.</param>
    /// <param name="isNew">Whether it is saved for the first time.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The work.</returns>
    public async Task SaveAsync(PayTaxReview review, bool isNew, CancellationToken cancellationToken)
    {
        review.ModifiedUtc = _clock.UtcNow;

        if (isNew)
        {
            await _store.CreateAsync(review, cancellationToken);
        }
        else
        {
            await _store.UpdateAsync(review, cancellationToken);
        }
    }
}
