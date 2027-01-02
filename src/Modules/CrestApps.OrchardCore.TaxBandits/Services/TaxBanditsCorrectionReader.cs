using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Reads what an amended Form 941, W-2 or 1099-NEC corrects.
/// </summary>
public sealed class TaxBanditsCorrectionReader
{
    private readonly IPayrollFilingManager _filings;
    private readonly ITaxFormManager _forms;
    private readonly IEFileSubmissionManager _submissions;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsCorrectionReader"/> class.
    /// </summary>
    /// <param name="filings">The filings, for the one being corrected.</param>
    /// <param name="forms">The tax forms, for the rates of the year.</param>
    /// <param name="submissions">The submissions, for the choices of an earlier attempt.</param>
    public TaxBanditsCorrectionReader(IPayrollFilingManager filings, ITaxFormManager forms, IEFileSubmissionManager submissions)
    {
        _filings = filings;
        _forms = forms;
        _submissions = submissions;
    }

    /// <summary>
    /// Lists the lines of Form 941-X.
    /// </summary>
    /// <param name="amended">The amended filing.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The lines, or <see langword="null"/> when the filing it corrects or the form is gone.</returns>
    public async Task<IReadOnlyList<Form941XLine>> ListLinesAsync(PayrollFiling amended, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(amended);

        return await _filings.FindAmendedAsync(amended, cancellationToken) is { } filed && await _forms.FindByNameAsync(amended.Form, cancellationToken) is { } form
            ? Form941XLines.List(form, filed, amended)
            : null;
    }

    /// <summary>
    /// Reads what amended Forms W-2 correct.
    /// </summary>
    /// <param name="amended">The amended filing.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The corrections, or <see langword="null"/> when the filing it corrects or the form is gone.</returns>
    public async Task<TaxBanditsWageCorrections> ReadWagesAsync(PayrollFiling amended, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(amended);

        return await _filings.FindAmendedAsync(amended, cancellationToken) is { } filed && await _forms.FindByNameAsync(amended.Form, cancellationToken) is { } form
            ? new TaxBanditsWageCorrections(form, FormW2cPerson.Pair(filed, amended))
            : null;
    }

    /// <summary>
    /// Reads what amended Forms 1099-NEC correct.
    /// </summary>
    /// <param name="amended">The amended filing.</param>
    /// <param name="state">The state to correct, or <see langword="null"/> for the Internal Revenue Service.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The corrections, or <see langword="null"/> when the filing it corrects or the form is gone.</returns>
    public async Task<TaxBanditsContractorCorrections> ReadContractorsAsync(PayrollFiling amended, string state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(amended);

        return await _filings.FindAmendedAsync(amended, cancellationToken) is { } filed && await _forms.FindByNameAsync(amended.Form, cancellationToken) is { } form
            ? new TaxBanditsContractorCorrections(form, state, FormW2cPerson.Pair(filed, amended))
            : null;
    }

    /// <summary>
    /// Lists the Forms 1099-NEC TaxBandits filed before an amended filing. A contractor an earlier correction left out is
    /// only in the one before it, so every one of them is listed.
    /// </summary>
    /// <param name="amended">The amended filing.</param>
    /// <param name="state">The state that got its copies, or <see langword="null"/> for the Internal Revenue Service.</param>
    /// <param name="isTest">Whether the ones in the sandbox are wanted.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The submissions with an answer, the last one first.</returns>
    public async Task<IReadOnlyList<TaxBanditsFiledForms>> ListFiledAsync(PayrollFiling amended, string state, bool isTest, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(amended);

        var filed = new List<TaxBanditsFiledForms>();
        var seen = new HashSet<string>(StringComparer.Ordinal) { amended.ItemId };
        var targetType = state is null ? PayrollConstants.FilingEFileTargetType : TaxBanditsStateCopies.TargetTypeOf(state);

        for (var filing = await _filings.FindAmendedAsync(amended, cancellationToken); filing is not null && seen.Add(filing.ItemId); filing = await _filings.FindAmendedAsync(filing, cancellationToken))
        {
            var formName = string.IsNullOrEmpty(filing.AmendsId) || (await ReadContractorsAsync(filing, state, cancellationToken))?.IsOriginals == true
                ? TaxBanditsForms.Form1099Nec
                : TaxBanditsForms.Form1099NecCorrection;

            // The agency took some of the forms of a rejected submission.
            filed.AddRange((await _submissions.ListAsync(targetType, filing.ItemId, cancellationToken))
                .Where(submission => submission.Transport == TaxBanditsConstants.TransportName && submission.IsTest == isTest && submission.Status is EFileSubmissionStatus.Accepted or EFileSubmissionStatus.Rejected)
                .Select(submission => TaxBanditsReturnId.Parse(submission.ExternalId))
                .Where(id => id is not null)
                .Select(id => new TaxBanditsFiledForms(formName, id)));
        }

        return filed;
    }

    /// <summary>
    /// Lists the states that get copies of a filing's Forms W-2 or 1099-NEC, or corrections of them.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The states' two letters.</returns>
    public async Task<IReadOnlyList<string>> ListStatesAsync(PayrollFiling filing, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filing);

        if (TaxBanditsForms.CanFile(filing) && TaxBanditsForms.NameOf(filing) == TaxBanditsForms.Form1099NecCorrection)
        {
            return (await ReadContractorsAsync(filing, state: null, cancellationToken))?.ListStates() ?? [];
        }

        return !TaxBanditsForms.CanFile(filing) || TaxBanditsForms.NameOf(filing) != TaxBanditsForms.FormW2C
            ? TaxBanditsForms.StatesOf(filing)
            : (await ReadWagesAsync(filing, cancellationToken))?.ListStates() ?? [];
    }

    /// <summary>
    /// Gets the choices of the last attempt, so a person doesn't type the explanation again after a rejection.
    /// </summary>
    /// <param name="amended">The amended filing.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The choices, or none.</returns>
    public async Task<IReadOnlyDictionary<string, string>> GetLastChoicesAsync(PayrollFiling amended, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(amended);

        return (await _submissions.ListAsync(PayrollConstants.FilingEFileTargetType, amended.ItemId, cancellationToken))
            .FirstOrDefault(submission => submission.Transport == TaxBanditsConstants.TransportName)?.Options ?? [];
    }
}
