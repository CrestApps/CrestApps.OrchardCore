using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.TaxBandits.ViewModels;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Reads where the copies of each state on a filing's Forms W-2 or 1099-NEC stand.
/// </summary>
public sealed class TaxBanditsStateCopiesReader
{
    private readonly IPayrollFilingManager _filings;
    private readonly IEFileSubmissionManager _submissions;
    private readonly TaxBanditsCorrectionReader _corrections;

    public TaxBanditsStateCopiesReader(IPayrollFilingManager filings, IEFileSubmissionManager submissions, TaxBanditsCorrectionReader corrections)
    {
        _filings = filings;
        _submissions = submissions;
        _corrections = corrections;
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

        foreach (var state in await _corrections.ListStatesAsync(filing, cancellationToken))
        {
            rows.Add(await ReadAsync(filing, state, cancellationToken));
        }

        return rows;
    }

    /// <summary>
    /// Lists the people on a state's copies, or on its corrections.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <param name="state">The state's two letters.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The people, with what was filed before on a correction.</returns>
    public async Task<IReadOnlyList<TaxBanditsStateCopiesPerson>> ListPeopleAsync(PayrollFiling filing, string state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filing);

        if (TaxBanditsForms.NameOf(filing) == TaxBanditsForms.Form1099NecCorrection)
        {
            return await _corrections.ReadContractorsAsync(filing, state, cancellationToken) is { } changes
                ? [.. changes.Changed.Concat(changes.New).Select(person => new TaxBanditsStateCopiesPerson(person.Subject.Name, changes.WagesOf(person.Now), 0, changes.WagesOf(person.Before)))]
                : [];
        }

        if (!string.IsNullOrEmpty(filing.AmendsId))
        {
            return (await _corrections.ReadWagesAsync(filing, cancellationToken))?.For(state)
                .Select(person => (person.Subject.Name, Places: TaxBanditsWageCorrections.PlacesOf(person, state).Where(place => !place.Known.IsLocal).ToList()))
                .Select(person => new TaxBanditsStateCopiesPerson(
                    person.Name,
                    person.Places.Sum(place => place.Now?.Wages ?? 0),
                    person.Places.Sum(place => place.Now?.Tax ?? 0),
                    person.Places.Sum(place => place.Before?.Wages ?? 0),
                    person.Places.Sum(place => place.Before?.Tax ?? 0)))
                .ToList() ?? [];
        }

        return
        [
            .. filing.People
                .Select(person => (person.Name, Amounts: person.JurisdictionAmounts.Where(amount => (amount.Wages != 0 || amount.Tax != 0) && string.Equals(amount.Region, $"US-{state}", StringComparison.OrdinalIgnoreCase)).ToList()))
                .Where(person => person.Amounts.Count > 0)
                .Select(person => new TaxBanditsStateCopiesPerson(
                    person.Name,
                    person.Amounts.Where(amount => !amount.IsLocal).Sum(amount => amount.Wages),
                    person.Amounts.Where(amount => !amount.IsLocal).Sum(amount => amount.Tax))),
        ];
    }

    private async Task<TaxBanditsStateCopiesRow> ReadAsync(PayrollFiling filing, string state, CancellationToken cancellationToken)
    {
        var row = new TaxBanditsStateCopiesRow
        {
            State = state,
            Forms = (await ListPeopleAsync(filing, state, cancellationToken)).Count,
            HasPage = TaxBanditsForms.SendsTo(state, filing),
        };

        if (row.HasPage)
        {
            var submissions = await _submissions.ListAsync(TaxBanditsStateCopies.TargetTypeOf(state), filing.ItemId, cancellationToken);

            row.Last = submissions.FirstOrDefault(submission => !submission.IsTest) ?? (submissions.Count > 0 ? submissions[0] : null);
        }
        else if (!TaxBanditsForms.IsContractors(filing) && string.IsNullOrEmpty(filing.AmendsId) && TaxBanditsForms.FormOf(state) is { } form)
        {
            row.GoesWithForm = true;
            row.FormFilingId = (await _filings.FindCurrentAsync(filing.EmployerId, form, filing.Year, 0, cancellationToken))?.ItemId;
        }

        return row;
    }
}
