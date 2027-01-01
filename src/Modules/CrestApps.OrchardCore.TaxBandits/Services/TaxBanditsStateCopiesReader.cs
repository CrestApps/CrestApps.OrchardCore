using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.TaxBandits.ViewModels;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Reads where the copies of each state on a filing's Forms W-2 stand.
/// </summary>
internal sealed class TaxBanditsStateCopiesReader
{
    private readonly IPayrollFilingManager _filings;
    private readonly IEFileSubmissionManager _submissions;

    public TaxBanditsStateCopiesReader(IPayrollFilingManager filings, IEFileSubmissionManager submissions)
    {
        _filings = filings;
        _submissions = submissions;
    }

    /// <summary>
    /// Reads the states.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>One row for each state.</returns>
    public async Task<IReadOnlyList<TaxBanditsStateCopiesRow>> ReadAsync(PayrollFiling filing, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filing);

        var rows = new List<TaxBanditsStateCopiesRow>();

        foreach (var state in TaxBanditsForms.StatesOf(filing))
        {
            rows.Add(await ReadAsync(filing, state, cancellationToken));
        }

        return rows;
    }

    private async Task<TaxBanditsStateCopiesRow> ReadAsync(PayrollFiling filing, string state, CancellationToken cancellationToken)
    {
        var row = new TaxBanditsStateCopiesRow
        {
            State = state,
            Forms = filing.People.Count(person => person.JurisdictionAmounts.Any(amount => (amount.Wages != 0 || amount.Tax != 0) && string.Equals(amount.Region, $"US-{state}", StringComparison.OrdinalIgnoreCase))),
            HasPage = TaxBanditsForms.CopyStates.Contains(state),
        };

        if (row.HasPage)
        {
            var submissions = await _submissions.ListAsync(TaxBanditsStateCopies.TargetTypeOf(state), filing.ItemId, cancellationToken);

            row.Last = submissions.FirstOrDefault(submission => !submission.IsTest) ?? (submissions.Count > 0 ? submissions[0] : null);
        }
        else if (TaxBanditsForms.FormOf(state) is { } form)
        {
            row.GoesWithForm = true;
            row.FormFilingId = (await _filings.FindCurrentAsync(filing.EmployerId, form, filing.Year, 0, cancellationToken))?.ItemId;
        }

        return row;
    }
}
