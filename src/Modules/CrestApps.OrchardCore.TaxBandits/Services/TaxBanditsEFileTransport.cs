using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// The TaxBandits filing channel: it saves the return with TaxBandits, has it sent to the Internal Revenue Service and
/// asks for the answer. A test submission goes to the sandbox with the sandbox's keys.
/// </summary>
public sealed class TaxBanditsEFileTransport : IEFileTransport
{
    private static readonly LocalizationSource _displayName = LocalizationSource.Create<TaxBanditsEFileTransport>("TaxBandits");

    // How long a return that was sent without an answer may still show as only saved.
    private static readonly TimeSpan _unsentAfter = TimeSpan.FromHours(1);

    // The words of the error for an employer that Vermont doesn't know TaxBandits files for.
    private const string _needsApproval = "Third-Party Authorization";

    private readonly TaxBanditsClient _client;
    private readonly TaxBanditsKeysReader _keys;
    private readonly IPayrollFilingManager _filings;
    private readonly IEmployerManager _employers;
    private readonly IEFileSubmissionManager _submissions;
    private readonly TaxBanditsStatementSender _statements;
    private readonly TaxBanditsCorrectionReader _corrections;
    private readonly TaxBanditsRecipientReader _recipients;
    private readonly IClock _clock;
    private readonly ILocalClock _localClock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsEFileTransport"/> class.
    /// </summary>
    /// <param name="client">Calls TaxBandits.</param>
    /// <param name="keys">Reads the keys of the account.</param>
    /// <param name="filings">The payroll filings.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="submissions">The submissions, for a return TaxBandits holds already.</param>
    /// <param name="statements">Sends the forms that are one for each person.</param>
    /// <param name="corrections">Reads what amended forms correct.</param>
    /// <param name="recipients">The tax ids of people.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The site's clock, for the day a return was filed.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxBanditsEFileTransport(
        TaxBanditsClient client,
        TaxBanditsKeysReader keys,
        IPayrollFilingManager filings,
        IEmployerManager employers,
        IEFileSubmissionManager submissions,
        TaxBanditsStatementSender statements,
        TaxBanditsCorrectionReader corrections,
        TaxBanditsRecipientReader recipients,
        IClock clock,
        ILocalClock localClock,
        ILogger<TaxBanditsEFileTransport> logger,
        IStringLocalizer<TaxBanditsEFileTransport> stringLocalizer)
    {
        _client = client;
        _keys = keys;
        _filings = filings;
        _employers = employers;
        _submissions = submissions;
        _statements = statements;
        _corrections = corrections;
        _recipients = recipients;
        _clock = clock;
        _localClock = localClock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name
        => TaxBanditsConstants.TransportName;

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource DisplayName
        => _displayName;

    /// <inheritdoc />
    public bool IsManual
        => false;

    /// <inheritdoc />
    public bool SupportsTestSubmissions
        => true;

    /// <inheritdoc />
    public bool CanSend(EFileTarget target, string format)
        => format == TaxBanditsConstants.FormatName && TaxBanditsForms.CanFile(target);

    /// <inheritdoc />
    public async Task<EFileTransportResult> SendAsync(EFileSubmission submission, EFilePayload payload, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(submission);
        ArgumentNullException.ThrowIfNull(payload);

        var (formName, filing, state, employer) = await FindAsync(submission, cancellationToken);
        var keys = await _keys.GetAsync(submission.IsTest);

        if (TaxBanditsForms.IsStatements(formName) && keys is not null)
        {
            try
            {
                var statements = JsonNode.Parse(payload.Content).AsObject();

                if (formName == TaxBanditsForms.Form1099NecCorrection)
                {
                    var filed = await _corrections.ListFiledAsync(await _filings.FindByIdAsync(submission.TargetId, cancellationToken), state, submission.IsTest, cancellationToken);

                    if (await _statements.AddFiledAsync(keys, filed, filing, state, statements, cancellationToken) is { } failure)
                    {
                        return failure;
                    }
                }

                return await _statements.SendAsync(keys, formName, filing, state, statements, await ListHeldAsync(submission, cancellationToken), cancellationToken);
            }
            catch (TaxBanditsSignInException exception)
            {
                return Failed(null, S["TaxBandits refused the keys, so nothing was sent: {0}", exception.Answer]);
            }
        }

        var settings = employer.GetTaxBanditsSettings();
        var isState = TaxBanditsStateReturns.IsReturn(formName);
        var pin = isState ? null : await _keys.GetPinAsync(settings);

        if (isState && keys is null)
        {
            return Failed(null, S["Nothing was sent: the keys of TaxBandits could not be read. Enter them again."]);
        }

        if (formName is null || keys is null || (!isState && string.IsNullOrEmpty(pin)))
        {
            return Failed(null, S["Nothing was sent: the keys of TaxBandits or the employer's signature PIN could not be read. Enter them again."]);
        }

        var content = JsonNode.Parse(payload.Content).AsObject();

        if (isState)
        {
            await AddTaxIdsAsync(content[TaxBanditsForms.RecordsOf(formName)][0]["ReturnData"].AsObject(), cancellationToken);
        }
        else
        {
            content[$"{formName}Records"][0]["ReturnHeader"]["SignatureDetails"][settings.SignatureMethod == TaxBanditsSignatureMethod.ReportingAgent ? "ReportingAgentPIN" : "OnlineSignaturePIN"] = new JsonObject { ["PIN"] = pin };
        }

        TaxBanditsReturnId id;
        string businessId;

        try
        {
            (id, businessId, var failure) = await SaveAsync(keys, formName, content, await FindHeldAsync(submission, cancellationToken), cancellationToken);

            if (failure is not null)
            {
                return failure;
            }
        }
        catch (TaxBanditsSignInException exception)
        {
            return Failed(null, S["TaxBandits refused the keys, so nothing was sent: {0}", exception.Answer]);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception, "TaxBandits could not be reached to save the submission of filing '{FilingId}'.", submission.TargetId);

            return Failed(null, S["TaxBandits could not be reached, so nothing was sent to the agency. Try again later."]);
        }

        if (formName != TaxBanditsStateReturns.VermontWages)
        {
            return await TransmitAsync(keys, formName, id, submission.TargetId);
        }

        // Vermont takes the return only from someone the employer approved there: TaxBandits is told of the approval before
        // it sends, and asks for one when it has none.
        var account = TaxBanditsAnswer.Text(content[TaxBanditsForms.RecordsOf(formName)][0]["ReturnData"]["FormC101"].AsObject(), "UIIdNumber");

        if (submission.Options.ContainsKey(TaxBanditsOptions.VermontApproved))
        {
            await AuthorizeAsync(keys, formName, businessId, account, isApproved: true, submission.TargetId);
        }

        var result = await TransmitAsync(keys, formName, id, submission.TargetId);

        if (result.Status == EFileSubmissionStatus.Failed && result.Messages.Any(message => message.Contains(_needsApproval, StringComparison.OrdinalIgnoreCase)))
        {
            await AuthorizeAsync(keys, formName, businessId, account, isApproved: false, submission.TargetId);
            result.Messages.Clear();
            result.Messages.Add(S["Nothing was sent to Vermont yet. TaxBandits asked its Department of Labor to be the employer's third-party administrator: approve the request on the department's site, then submit the form again and mark that it is approved."]);
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<EFileTransportResult> CheckAsync(EFileSubmission submission, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(submission);

        var waiting = new EFileTransportResult { Status = EFileSubmissionStatus.Submitted };
        var (formName, filing, state, _) = await FindAsync(submission, cancellationToken);

        if (formName is null || TaxBanditsReturnId.Parse(submission.ExternalId) is not { } id || await _keys.GetAsync(submission.IsTest) is not { } keys)
        {
            return waiting;
        }

        if (TaxBanditsForms.IsStatements(formName))
        {
            return await CompleteAsync(submission, await _statements.CheckAsync(keys, formName, filing, state, id, submission.SubmittedUtc, _unsentAfter, cancellationToken));
        }

        var answer = await _client.GetStatusAsync(keys, formName, id, cancellationToken);

        switch (answer.RecordStatus?.ToUpperInvariant())
        {
            case "ACCEPTED":
                return await AcceptedAsync(submission, answer, id);
            case "REJECTED":
                var rejected = new EFileTransportResult { Status = EFileSubmissionStatus.Rejected };

                Add(rejected, answer.ListErrors(), S["{0} rejected the return and TaxBandits gave no reason: see it in the TaxBandits console.", AgencyOf(formName)]);

                if (!TaxBanditsStateReturns.IsReturn(formName))
                {
                    rejected.Messages.Add(S["Correct it and submit it again within 10 days, and it counts as received on the day of the first rejection."]);
                }

                return rejected;
            case "CREATED" when submission.SubmittedUtc is { } sent && _clock.UtcNow - sent > _unsentAfter:
                return Failed(id, S["TaxBandits holds the return but never sent it to the agency: submit it again."]);
            default:
                return waiting;
        }
    }

    private LocalizedString AgencyOf(string formName)
        => TaxBanditsStateReturns.IsReturn(formName) ? S["The state's tax agency"] : S["The Internal Revenue Service"];

    // A state that lists people gets their tax ids, which the file kept here doesn't have.
    private async Task AddTaxIdsAsync(JsonObject data, CancellationToken cancellationToken)
    {
        foreach (var person in data.SelectMany(form => form.Value is JsonObject lines ? lines.Select(line => line.Value).OfType<JsonArray>() : []).SelectMany(list => list.OfType<JsonObject>()).Where(entry => entry.ContainsKey("SSN")))
        {
            var recipient = await _recipients.GetAsync(TaxBanditsAnswer.Text(person, "EmployeeSequenceId") ?? TaxBanditsAnswer.Text(person, "EmpSequenceId"), cancellationToken);

            person["SSN"] = TaxBanditsText.Digits(recipient.TaxId) is { Length: > 0 } digits ? digits : null;
        }
    }

    // What the state says of it shows as the return is sent, so an answer here changes nothing.
    private async Task AuthorizeAsync(TaxBanditsKeys keys, string formName, string businessId, string account, bool isApproved, string filingId)
    {
        try
        {
            await _client.AuthorizeAsync(keys, formName, businessId, account, isApproved, CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "TaxBandits did not answer about the approval of the employer of filing '{FilingId}' in Vermont.", filingId);
        }
    }

    // Saves the return as a new one, or in place of the one TaxBandits holds from a rejected or failed attempt, which it
    // sends again at no cost.
    private async Task<(TaxBanditsReturnId Id, string BusinessId, EFileTransportResult Failure)> SaveAsync(TaxBanditsKeys keys, string formName, JsonObject content, TaxBanditsReturnId held, CancellationToken cancellationToken)
    {
        TaxBanditsAnswer answer = null;

        if (held is not null)
        {
            var update = content.DeepClone().AsObject();

            update["SubmissionId"] = held.SubmissionId;
            update[TaxBanditsForms.RecordsOf(formName)][0]["RecordId"] = held.RecordId;
            answer = await _client.SaveAsync(keys, formName, update, isUpdate: true, cancellationToken);

            // It was deleted in the console.
            if (answer.StatusCode == HttpStatusCode.NotFound)
            {
                held = null;
                answer = null;
            }
        }

        answer ??= await _client.SaveAsync(keys, formName, content, isUpdate: false, cancellationToken);

        if (answer.Record is null || (answer.RecordId ?? held?.RecordId) is not { } recordId || (answer.SubmissionId ?? held?.SubmissionId) is not { } submissionId)
        {
            var failure = Failed(held);

            Add(failure, answer.ListErrors(), S["TaxBandits did not take the return and gave no reason (status {0}).", (int)answer.StatusCode]);

            return (null, null, failure);
        }

        return (new TaxBanditsReturnId(submissionId, recordId), TaxBanditsAnswer.Text(answer.Record, "BusinessId"), null);
    }

    // From here on the return may reach the agency, so the call isn't cancelled, and an answer that didn't come counts as
    // sent: it is asked for later, and never sent twice.
    private async Task<EFileTransportResult> TransmitAsync(TaxBanditsKeys keys, string formName, TaxBanditsReturnId id, string filingId)
    {
        var result = new EFileTransportResult { Status = EFileSubmissionStatus.Submitted, ExternalId = id.ToString() };

        try
        {
            var answer = await _client.TransmitAsync(keys, formName, id, CancellationToken.None);

            if (answer.Record is not null)
            {
                result.Messages.Add(S["{0} gets the return through TaxBandits. Its answer is asked for automatically.", AgencyOf(formName)]);

                return result;
            }

            // An answer that isn't TaxBandits' own says nothing of the return.
            if (answer.Body is not null)
            {
                var failure = Failed(id);

                Add(
                    failure,
                    answer.ListErrors(),
                    answer.StatusCode == HttpStatusCode.PaymentRequired
                        ? S["TaxBandits did not send the return: the account has too few credits."]
                        : S["TaxBandits did not send the return and gave no reason (status {0}).", (int)answer.StatusCode]);

                return failure;
            }
        }
        catch (TaxBanditsSignInException exception)
        {
            return Failed(id, S["TaxBandits refused the keys, so nothing was sent: {0}", exception.Answer]);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "TaxBandits did not confirm that it sent the return of filing '{FilingId}'.", filingId);
        }

        result.Messages.Add(S["TaxBandits did not confirm that it sent the return. It is asked again automatically: don't file it another way until it answers."]);

        return result;
    }

    // TaxBandits gives no day for a set of statements: they count as filed the day they were sent.
    private async Task<EFileTransportResult> CompleteAsync(EFileSubmission submission, EFileTransportResult result)
    {
        if (result.Status == EFileSubmissionStatus.Accepted)
        {
            result.FiledOn = await LocalDayAsync(submission.SubmittedUtc ?? _clock.UtcNow);
        }

        return result;
    }

    private async Task<DateOnly> LocalDayAsync(DateTime utc)
        => DateOnly.FromDateTime((await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)))).DateTime);

    private async Task<EFileTransportResult> AcceptedAsync(EFileSubmission submission, TaxBanditsAnswer answer, TaxBanditsReturnId id)
    {
        var reference = answer.Record?["FilingReference"] as JsonObject;
        var filed = DateTimeOffset.TryParse(TaxBanditsAnswer.Text(reference, "ElectronicPostMark"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var postmark)
            ? postmark.UtcDateTime
            : submission.SubmittedUtc ?? _clock.UtcNow;

        return new EFileTransportResult
        {
            Status = EFileSubmissionStatus.Accepted,
            // The agency's number when TaxBandits gives it, else its own number of the return.
            ConfirmationNumber = TaxBanditsAnswer.Text(reference, "RefNumber") ?? id.RecordId,
            FiledOn = await LocalDayAsync(filed),
        };
    }

    // A state's reconciliation goes with its copies of the year's Forms W-2, which another filing has.
    // Corrections are of the people with a change, some of whom are only on the filing they correct.
    private async Task<PayrollFiling> FormsOfAsync(PayrollFiling filing, string state, CancellationToken cancellationToken)
    {
        if (TaxBanditsForms.NameOf(filing) == TaxBanditsForms.FormW2C && await _corrections.ReadWagesAsync(filing, cancellationToken) is { } corrections)
        {
            return new PayrollFiling { ItemId = filing.ItemId, Form = filing.Form, Year = filing.Year, People = [.. corrections.For(state).Select(person => person.Subject)] };
        }

        return TaxBanditsForms.StateOf(filing.Form) is null
            ? filing
            : await _filings.FindCurrentAsync(filing.EmployerId, UnitedStatesTaxForms.FormW2, filing.Year, 0, cancellationToken) ?? filing;
    }

    // The return TaxBandits holds from an earlier attempt that wasn't accepted.
    private async Task<TaxBanditsReturnId> FindHeldAsync(EFileSubmission submission, CancellationToken cancellationToken)
        => await ListHeldAsync(submission, cancellationToken) is [var last, ..] ? last : null;

    // The last one first, as the submissions are listed.
    private async Task<IReadOnlyList<TaxBanditsReturnId>> ListHeldAsync(EFileSubmission submission, CancellationToken cancellationToken)
        => [.. (await _submissions.ListAsync(submission.TargetType, submission.TargetId, cancellationToken))
            .Where(earlier => earlier.Transport == Name && earlier.IsTest == submission.IsTest && earlier.Status is EFileSubmissionStatus.Rejected or EFileSubmissionStatus.Failed)
            .Select(earlier => TaxBanditsReturnId.Parse(earlier.ExternalId))
            .Where(id => id is not null)];

    // The form, the filing that has the forms to send, and the state that gets its copies.
    private async Task<(string FormName, PayrollFiling Filing, string State, Employer Employer)> FindAsync(EFileSubmission submission, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(submission.TargetId) || await _filings.FindByIdAsync(submission.TargetId, cancellationToken) is not { } filing)
        {
            return (null, null, null, null);
        }

        var state = TaxBanditsStateCopies.StateOf(submission.TargetType) ?? TaxBanditsForms.StateOf(filing.Form);

        // Someone who had no form gets an original one.
        if (TaxBanditsForms.NameOf(filing) == TaxBanditsForms.Form1099NecCorrection && await _corrections.ReadContractorsAsync(filing, state, cancellationToken) is { } contractors)
        {
            return (
                contractors.IsOriginals ? TaxBanditsForms.Form1099Nec : TaxBanditsForms.Form1099NecCorrection,
                new PayrollFiling { ItemId = filing.ItemId, Form = filing.Form, Year = filing.Year, People = [.. contractors.Subjects] },
                state,
                await _employers.FindByIdAsync(filing.EmployerId, cancellationToken));
        }

        return (TaxBanditsForms.NameOf(filing), await FormsOfAsync(filing, state, cancellationToken), state, await _employers.FindByIdAsync(filing.EmployerId, cancellationToken));
    }

    private static EFileTransportResult Failed(TaxBanditsReturnId id, LocalizedString message = null)
    {
        var result = new EFileTransportResult { Status = EFileSubmissionStatus.Failed, ExternalId = id?.ToString() };

        if (message is not null)
        {
            result.Messages.Add(message.Value);
        }

        return result;
    }

    private static void Add(EFileTransportResult result, IReadOnlyList<string> errors, LocalizedString otherwise)
    {
        foreach (var error in errors)
        {
            result.Messages.Add(error);
        }

        if (errors.Count == 0)
        {
            result.Messages.Add(otherwise.Value);
        }
    }
}
