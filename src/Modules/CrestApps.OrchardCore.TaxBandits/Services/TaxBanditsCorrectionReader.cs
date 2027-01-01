using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Reads what an amended Form 941 or an amended Form W-2 corrects.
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
    /// Lists the states that get copies of a filing's Forms W-2, or corrections of them.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The states' two letters.</returns>
    public async Task<IReadOnlyList<string>> ListStatesAsync(PayrollFiling filing, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filing);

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
