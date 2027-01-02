using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes Forms 940, 941, 941-X, 943, 944, 945, 1099-NEC and W-2, and a state's copies of the last two, as TaxBandits takes them. The file kept with a submission has no PIN
/// and no full tax id of a person.
/// </summary>
public sealed class TaxBanditsEFileFormat : IEFileFormat
{
    private static readonly LocalizationSource _displayName = LocalizationSource.Create<TaxBanditsEFileFormat>("Payroll form");

    private static readonly JsonSerializerOptions _options = new()
    {
        WriteIndented = true,
    };

    private readonly IEmployerManager _employers;
    private readonly TaxBanditsKeysReader _keys;
    private readonly ITaxAgencyManager _agencies;
    private readonly TaxBanditsRecipientReader _recipients;
    private readonly IPayrollFilingManager _filings;
    private readonly ITaxDepositManager _deposits;
    private readonly TaxBanditsCorrectionReader _corrections;
    private readonly TaxBanditsStateDetailReader _stateDetails;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsEFileFormat"/> class.
    /// </summary>
    /// <param name="employers">The employers.</param>
    /// <param name="keys">Reads the keys of the account.</param>
    /// <param name="agencies">The tax agencies, for the limits of the Internal Revenue Service.</param>
    /// <param name="recipients">Reads the people a form is for.</param>
    /// <param name="filings">The filings, for the year's Forms W-2 a state gets copies of.</param>
    /// <param name="deposits">The deposits, which Alabama asks for by month.</param>
    /// <param name="corrections">Reads what an amended Form 941 corrects.</param>
    /// <param name="stateDetails">The pay runs behind a state's return.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxBanditsEFileFormat(IEmployerManager employers, TaxBanditsKeysReader keys, ITaxAgencyManager agencies, TaxBanditsRecipientReader recipients, IPayrollFilingManager filings, ITaxDepositManager deposits, TaxBanditsCorrectionReader corrections, TaxBanditsStateDetailReader stateDetails, IStringLocalizer<TaxBanditsEFileFormat> stringLocalizer)
    {
        _employers = employers;
        _keys = keys;
        _agencies = agencies;
        _recipients = recipients;
        _filings = filings;
        _deposits = deposits;
        _corrections = corrections;
        _stateDetails = stateDetails;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name
        => TaxBanditsConstants.FormatName;

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource DisplayName
        => _displayName;

    /// <inheritdoc />
    public bool CanFileByHand
        => false;

    /// <inheritdoc />
    public bool CanWrite(EFileTarget target)
        => TaxBanditsForms.CanFile(target);

    /// <inheritdoc />
    public async Task<EFilePayload> WriteAsync(EFileTarget target, EFileSubmission submission, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(submission);

        var payload = new EFilePayload { ContentType = "application/json" };

        var copies = target.Document as TaxBanditsStateCopies;

        if (!CanWrite(target) || (copies?.Filing ?? target.Document as PayrollFiling) is not { } filing || await _employers.FindByIdAsync(filing.EmployerId, cancellationToken) is not { } employer)
        {
            payload.Problems.Add(S["The document is not a payroll filing TaxBandits files."]);

            return payload;
        }

        if (await _keys.GetAsync(submission.IsTest) is null)
        {
            payload.Problems.Add(submission.IsTest
                ? S["TaxBandits takes no tests yet: enter the keys of the sandbox under 'Settings' › 'TaxBandits'."]
                : S["TaxBandits is not set up: enter the live keys under 'Settings' › 'TaxBandits'."]);
        }

        payload.FileName = $"{filing.Form}-{filing.Year}{(filing.Quarter == 0 ? string.Empty : $"-Q{filing.Quarter}")}{(copies is null ? string.Empty : $"-{copies.State}")}-TaxBandits.json";

        if (TaxBanditsForms.NameOf(filing) == TaxBanditsForms.FormW2C)
        {
            var corrections = await _corrections.ReadWagesAsync(filing, cancellationToken);

            if (corrections is null)
            {
                payload.Problems.Add(S["The forms these ones correct are not on record, so the corrections can't be worked out."]);

                return payload;
            }

            if (copies is null && corrections.People.All(person => person.Before is not null) && corrections.For(null).Count == 0)
            {
                payload.Problems.Add(corrections.ListStates().Count > 0
                    ? S["Only state amounts differ from the filed forms, which the Social Security Administration doesn't ask for: send each state its corrections."]
                    : S["Nothing differs from the filed form, so there is no Form W-2c to file."]);

                return payload;
            }

            payload.FileName = payload.FileName.Replace(filing.Form, filing.Form + "C", StringComparison.Ordinal);
            payload.Content = await WriteStatementsAsync(
                new TaxBanditsWageCorrectionWriter(filing, corrections, copies?.State, employer.GetTaxBanditsSettings(), payload.Problems, S),
                corrections.For(copies?.State).Select(person => person.Subject),
                employer,
                cancellationToken);

            return payload;
        }

        if (TaxBanditsForms.NameOf(filing) == TaxBanditsForms.Form1099NecCorrection)
        {
            await WriteContractorCorrectionsAsync(payload, filing, copies?.State, submission.IsTest, employer, cancellationToken);

            return payload;
        }

        if (TaxBanditsForms.IsStatements(TaxBanditsForms.NameOf(filing)))
        {
            var wages = filing;
            TaxBanditsStatementWriter writer;

            if (TaxBanditsForms.IsContractors(filing))
            {
                writer = new TaxBanditsContractorWriter(filing, filing.People, copies?.State, payload.Problems, S);
            }
            else if (copies is not null)
            {
                writer = new TaxBanditsStateCopyWriter(wages, copies.State, reconciliation: null, employer, payload.Problems, S);
            }
            else if (TaxBanditsForms.StateOf(filing.Form) is { } state)
            {
                wages = await _filings.FindCurrentAsync(filing.EmployerId, UnitedStatesTaxForms.FormW2, filing.Year, 0, cancellationToken);

                if (wages is null)
                {
                    payload.Problems.Add(S["Prepare the year's Forms W-2 first: the state gets its copies with this form."]);

                    return payload;
                }

                var deposits = (await _deposits.ListAsync(filing.EmployerId, new DateOnly(filing.Year, 1, 1), new DateOnly(filing.Year, 12, 31), cancellationToken))
                    .Where(deposit => deposit.Group == TaxLiabilityGroups.Withholding && string.Equals(deposit.Jurisdiction, $"US-{state}", StringComparison.OrdinalIgnoreCase))
                    .ToList();
                var reconciliation = new TaxBanditsReconciliationWriter(filing, employer, payload.Problems, S).Write(deposits, submission.Options.GetValueOrDefault(TaxBanditsOptions.Overpayment));

                writer = new TaxBanditsStateCopyWriter(wages, state, reconciliation, employer, payload.Problems, S);
            }
            else
            {
                writer = new TaxBanditsWageWriter(filing, employer.GetTaxBanditsSettings(), payload.Problems, S);
            }

            payload.Content = await WriteStatementsAsync(writer, wages.People, employer, cancellationToken);

            return payload;
        }

        if (TaxBanditsForms.NameOf(filing) == TaxBanditsForms.Form941X)
        {
            var lines = await _corrections.ListLinesAsync(filing, cancellationToken);
            var correction = new TaxBanditsCorrectionWriter(filing, lines, submission.Options, payload.Problems, S).Write(employer, employer.GetTaxBanditsSettings());

            payload.FileName = $"{filing.Form}X-{filing.Year}-Q{filing.Quarter}-TaxBandits.json";
            payload.Content = JsonSerializer.SerializeToUtf8Bytes(correction, _options);

            return payload;
        }

        if (TaxBanditsStateReturns.IsReturn(TaxBanditsForms.NameOf(filing)))
        {
            if (await _stateDetails.ReadAsync(filing, employer, cancellationToken) is not { } detail)
            {
                payload.Problems.Add(S["The form is no longer among the tax forms. Run the recipe with the payroll tax forms of its state."]);

                return payload;
            }

            var writer = TaxBanditsStateReturns.CreateWriter(filing, employer, detail, submission.Options, payload.Problems, S);

            payload.Content = JsonSerializer.SerializeToUtf8Bytes(writer.Write(), _options);

            return payload;
        }

        var agency = await _agencies.FindAsync(UnitedStatesTaxForms.Jurisdiction, FederalLiabilitySchedule.GroupOf(filing.Form), cancellationToken);

        if (agency is null)
        {
            payload.Problems.Add(S["The deposit rules of the Internal Revenue Service aren't on record. Run the recipe 'United States payroll taxes: the agencies and their deposit rules'."]);
        }

        var content = new TaxBanditsReturnWriter(filing, submission.Options, payload.Problems, agency?.WithReturnBelow, S).Write(employer, employer.GetTaxBanditsSettings());

        payload.Content = JsonSerializer.SerializeToUtf8Bytes(content, _options);

        return payload;
    }

    private async Task WriteContractorCorrectionsAsync(EFilePayload payload, PayrollFiling filing, string state, bool isTest, Employer employer, CancellationToken cancellationToken)
    {
        var corrections = await _corrections.ReadContractorsAsync(filing, state, cancellationToken);

        if (corrections is null)
        {
            payload.Problems.Add(S["The forms these ones correct are not on record, so the corrections can't be worked out."]);

            return;
        }

        if (corrections.Subjects.Count == 0)
        {
            payload.Problems.Add(corrections.ListStates().Count > 0
                ? S["Only state amounts differ from the filed forms, which the Internal Revenue Service doesn't ask for: send each state its corrections."]
                : S["Nothing differs from the filed forms, so there is no Form 1099-NEC to correct."]);

            return;
        }

        if (corrections.IsOriginals)
        {
            payload.Content = await WriteStatementsAsync(new TaxBanditsContractorWriter(filing, corrections.Subjects, state, payload.Problems, S), corrections.Subjects, employer, cancellationToken);

            return;
        }

        foreach (var person in corrections.New)
        {
            payload.Problems.Add(S["{0} was not on the filed forms and needs an original Form 1099-NEC, which can't go with corrections: file these forms on the agency's own site.", person.Subject.Name]);
        }

        if ((await _corrections.ListFiledAsync(filing, state, isTest, cancellationToken)).Count == 0)
        {
            payload.Problems.Add(isTest
                ? S["TaxBandits corrects only forms it filed, and its sandbox has no answer about these ones: test the filed forms first."]
                : S["TaxBandits corrects only forms it filed, and these ones were filed another way: correct them on the agency's own site."]);
        }

        payload.FileName = payload.FileName.Replace(filing.Form, filing.Form + "C", StringComparison.Ordinal);
        payload.Content = await WriteStatementsAsync(new TaxBanditsContractorCorrectionWriter(filing, corrections, payload.Problems, S), corrections.Subjects, employer, cancellationToken);
    }

    private async Task<byte[]> WriteStatementsAsync(TaxBanditsStatementWriter writer, IEnumerable<PayrollFilingPerson> people, Employer employer, CancellationToken cancellationToken)
    {
        var recipients = new Dictionary<string, TaxBanditsRecipient>(StringComparer.Ordinal);

        foreach (var person in people.Where(person => !string.IsNullOrEmpty(person.ProfileId)))
        {
            recipients[person.ProfileId] = await _recipients.GetAsync(person.ProfileId, cancellationToken);
        }

        return JsonSerializer.SerializeToUtf8Bytes(writer.Write(employer, recipients), _options);
    }
}
