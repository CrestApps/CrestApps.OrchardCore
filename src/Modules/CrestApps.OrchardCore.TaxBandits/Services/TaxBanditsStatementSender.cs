using System.Net;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Sends a set of statements, Forms 1099-NEC and W-2, where the agency answers for each person: it adds the tax ids on the
/// way, and sends again only the forms that were refused or never went out.
/// </summary>
public sealed class TaxBanditsStatementSender
{
    private readonly TaxBanditsClient _client;
    private readonly TaxBanditsRecipientReader _recipients;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsStatementSender"/> class.
    /// </summary>
    /// <param name="client">Calls TaxBandits.</param>
    /// <param name="recipients">Reads the people and their tax ids.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxBanditsStatementSender(
        TaxBanditsClient client,
        TaxBanditsRecipientReader recipients,
        IClock clock,
        ILogger<TaxBanditsStatementSender> logger,
        IStringLocalizer<TaxBanditsStatementSender> stringLocalizer)
    {
        _client = client;
        _recipients = recipients;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Adds to each correction the number of the filed form it corrects.
    /// </summary>
    /// <param name="keys">The keys of the account.</param>
    /// <param name="filed">The forms TaxBandits filed before, the last ones first.</param>
    /// <param name="filing">The filing with the people to correct.</param>
    /// <param name="state">The state that got its copies, or <see langword="null"/> for the federal agency.</param>
    /// <param name="content">The corrections.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why nothing can be sent, or <see langword="null"/> when every form was found.</returns>
    public async Task<EFileTransportResult> AddFiledAsync(TaxBanditsKeys keys, IReadOnlyList<TaxBanditsFiledForms> filed, PayrollFiling filing, string state, JsonObject content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filed);
        ArgumentNullException.ThrowIfNull(filing);
        ArgumentNullException.ThrowIfNull(content);

        var missing = content["ReturnData"].AsArray().OfType<JsonObject>().ToList();

        try
        {
            foreach (var forms in filed)
            {
                if (missing.Count == 0)
                {
                    break;
                }

                var accepted = (await _client.GetStatusAsync(keys, forms.FormName, forms.Id, cancellationToken)).ListStatements(state).Where(statement => statement.IsAccepted).ToList();

                foreach (var record in missing.ToList())
                {
                    if (accepted.FirstOrDefault(statement => statement.ProfileId == TaxBanditsAnswer.Text(record, "SequenceId")) is { } statement)
                    {
                        record["Manifest"]["PrevReportedRecordId"] = statement.RecordId;
                        missing.Remove(record);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is not TaxBanditsSignInException && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception, "TaxBandits could not be reached for the filed forms that filing '{FilingId}' corrects.", filing.ItemId);

            return Failed(null, [S["TaxBandits could not be reached, so nothing was sent to the agency. Try again later."]]);
        }

        return missing.Count == 0
            ? null
            : Failed(null, [.. missing.Select(record => S["TaxBandits has no accepted form of {0} to correct: correct it on the agency's own site.", filing.People.FirstOrDefault(person => person.ProfileId == TaxBanditsAnswer.Text(record, "SequenceId"))?.Name].Value)]);
    }

    /// <summary>
    /// Saves the forms with TaxBandits and has them sent. Nothing goes out unless every form was saved.
    /// </summary>
    /// <param name="keys">The keys of the account.</param>
    /// <param name="formName">The form as TaxBandits names it.</param>
    /// <param name="filing">The filing the forms are of.</param>
    /// <param name="state">The state that gets its copies, or <see langword="null"/> for the federal agency.</param>
    /// <param name="content">The forms, without the tax ids.</param>
    /// <param name="attempts">What TaxBandits holds from earlier attempts, the last one first.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What happened.</returns>
    public async Task<EFileTransportResult> SendAsync(TaxBanditsKeys keys, string formName, PayrollFiling filing, string state, JsonObject content, IReadOnlyList<TaxBanditsReturnId> attempts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filing);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(attempts);

        var held = attempts.Count > 0 ? attempts[0] : null;

        string submissionId;
        IReadOnlyList<string> recordIds;
        var kept = 0;

        try
        {
            var records = content["ReturnData"].AsArray();

            foreach (var record in records.OfType<JsonObject>())
            {
                var recipient = await _recipients.GetAsync(TaxBanditsAnswer.Text(record, "SequenceId"), cancellationToken);

                (string[] parts, string field) = formName switch
                {
                    TaxBanditsForms.FormW2 => (["Employee"], "SSN"),
                    TaxBanditsForms.Form1099NecCorrection => (["CorrectedRecipientData"], "TIN"),
                    TaxBanditsForms.FormW2C => (["PrevReportedEmployeeData", "CorrectedEmployeeData"], "SSN"),
                    _ => (new[] { "Recipient" }, "TIN"),
                };

                foreach (var part in parts.Select(part => record[part]).OfType<JsonObject>())
                {
                    part[field] = TaxBanditsText.Digits(recipient.TaxId) is { Length: > 0 } digits ? digits : null;
                }
            }

            TaxBanditsAnswer answer = null;

            if (held is not null)
            {
                var earlier = new List<TaxBanditsStatement>();
                var last = 0;

                foreach (var attempt in attempts.DistinctBy(attempt => attempt.SubmissionId))
                {
                    var status = await _client.GetStatusAsync(keys, formName, attempt, cancellationToken);

                    // Without knowing which forms the agency has, sending them again could file them twice. Only an id that
                    // TaxBandits doesn't know has none.
                    if (status.StatusCode != HttpStatusCode.NotFound && (status.Body is null || (int)status.StatusCode >= 300))
                    {
                        return Failed(held, [S["TaxBandits did not say what became of the forms sent before (status {0}), so nothing was sent to the agency. Try again later.", (int)status.StatusCode]]);
                    }

                    earlier.AddRange(status.ListStatements(state).Where(statement => statement.ProfileId is not null && statement.RecordId is not null));
                    last = attempt == held ? earlier.Count : last;
                }

                if (earlier.Count > 0)
                {
                    // TaxBandits takes the correction of a state's copy but doesn't send it again, so the rejected ones go
                    // in a submission of their own. Of a Form 1099-NEC it takes only one correction, so that one is used.
                    var again = last == 0 || (state is not null && formName != TaxBanditsForms.Form1099NecCorrection && earlier.Take(last).Any(statement => statement.IsRejected));

                    kept = Continue(records, earlier, again ? 0 : last);

                    if (records.Count == 0)
                    {
                        // Every form is with the agency already: only its answer is missing.
                        return Sent(held, S["The forms were sent before. Their answer is asked for automatically."]);
                    }

                    if (!again)
                    {
                        content["SubmissionManifest"]["SubmissionId"] = held.SubmissionId;
                        answer = await _client.SaveAsync(keys, formName, content, isUpdate: true, cancellationToken);
                    }
                }
            }

            answer ??= await _client.SaveAsync(keys, formName, content, isUpdate: false, cancellationToken);

            var saved = answer.ListStatements(state);

            submissionId = answer.SubmissionId ?? held?.SubmissionId;
            recordIds = [.. saved.Where(statement => statement.RecordId is not null && statement.Errors.Count == 0).Select(statement => statement.RecordId)];

            if (submissionId is null || recordIds.Count < records.Count)
            {
                // The good ones stay saved, unsent, so the next attempt completes them.
                return Failed(submissionId is null ? null : new TaxBanditsReturnId(submissionId), Messages(filing, saved), answer, S["TaxBandits did not take the forms and gave no reason (status {0}).", (int)answer.StatusCode]);
            }
        }
        catch (Exception exception) when (exception is not TaxBanditsSignInException && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception, "TaxBandits could not be reached to save the forms of filing '{FilingId}'.", filing.ItemId);

            return Failed(held, [S["TaxBandits could not be reached, so nothing was sent to the agency. Try again later."]]);
        }

        var result = await TransmitAsync(keys, formName, filing, new TaxBanditsReturnId(submissionId), recordIds, state);

        if (kept > 0)
        {
            result.Messages.Add(S.Plural(
                kept,
                "1 form is with the agency already and wasn't sent again. If something on it changed, it needs a corrected form: amend the filing once it is filed.",
                "{0} forms are with the agency already and weren't sent again. If something on one of them changed, it needs a corrected form: amend the filing once it is filed."));
        }

        return result;
    }

    /// <summary>
    /// Asks for the answers. They count once no form is waiting.
    /// </summary>
    /// <param name="keys">The keys of the account.</param>
    /// <param name="formName">The form as TaxBandits names it.</param>
    /// <param name="filing">The filing the forms are of.</param>
    /// <param name="state">The state that got its copies, or <see langword="null"/> for the federal agency.</param>
    /// <param name="id">The forms at TaxBandits.</param>
    /// <param name="sentUtc">When they were sent.</param>
    /// <param name="unsentAfter">How long a form that was sent may still show as only saved.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Where the forms stand.</returns>
    public async Task<EFileTransportResult> CheckAsync(TaxBanditsKeys keys, string formName, PayrollFiling filing, string state, TaxBanditsReturnId id, DateTime? sentUtc, TimeSpan unsentAfter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filing);

        var people = filing.People.Select(person => person.ProfileId).ToHashSet(StringComparer.Ordinal);

        // A form of someone no longer in the filing says nothing of it.
        var statements = (await _client.GetStatusAsync(keys, formName, id, cancellationToken)).ListStatements(state)
            .Where(statement => people.Contains(statement.ProfileId ?? string.Empty))
            .ToList();

        if (statements.Count == 0 || statements.Any(statement => !statement.IsAccepted && !statement.CanBeSent))
        {
            return new EFileTransportResult { Status = EFileSubmissionStatus.Submitted };
        }

        if (statements.Any(statement => !statement.IsAccepted && !statement.IsRejected))
        {
            return sentUtc is { } sent && _clock.UtcNow - sent > unsentAfter
                ? Failed(id, [S["TaxBandits holds some of the forms but never sent them to the agency: submit the filing again, and only those are sent."]])
                : new EFileTransportResult { Status = EFileSubmissionStatus.Submitted };
        }

        var refused = statements.Any(statement => statement.IsRejected);
        var result = new EFileTransportResult
        {
            Status = refused ? EFileSubmissionStatus.Rejected : EFileSubmissionStatus.Accepted,
            ConfirmationNumber = refused ? null : id.SubmissionId,
        };

        foreach (var message in Messages(filing, statements))
        {
            result.Messages.Add(message);
        }

        if (refused)
        {
            result.Messages.Add(S["{0} of {1} forms were accepted. Correct the others and submit the filing again: only the forms that were rejected are sent.", statements.Count(statement => statement.IsAccepted), statements.Count]);
        }
        else if (result.Messages.Count > 0)
        {
            result.Messages.Add(S["The agency accepted these forms with errors and expects a correction."]);
        }

        // Such as the state's own yearly form, which TaxBandits doesn't file.
        foreach (var info in statements.Where(statement => statement.IsAccepted && state is not null).Select(statement => statement.Info).Where(info => info is not null).Distinct(StringComparer.Ordinal))
        {
            result.Messages.Add(info);
        }

        return result;
    }

    // Keeps the forms that may be sent, each in place of the one in the last attempt when that one goes on, and counts the
    // ones the agency has.
    private static int Continue(JsonArray records, List<TaxBanditsStatement> earlier, int last)
    {
        var all = records.Count;

        foreach (var record in records.OfType<JsonObject>().ToList())
        {
            var profileId = TaxBanditsAnswer.Text(record, "SequenceId");

            if (earlier.Any(statement => statement.ProfileId == profileId && !statement.CanBeSent))
            {
                records.Remove(record);
            }
            else if (earlier.Take(last).FirstOrDefault(statement => statement.ProfileId == profileId) is { } statement)
            {
                // A correction has it elsewhere, and TaxBandits saves a second one when it isn't there.
                (record["Manifest"] as JsonObject ?? record)["RecordId"] = statement.RecordId;
            }
        }

        return all - records.Count;
    }

    // From here on the forms may reach the agency, so the call isn't cancelled, and an answer that didn't come counts as
    // sent: it is asked for later, and never sent twice.
    private async Task<EFileTransportResult> TransmitAsync(TaxBanditsKeys keys, string formName, PayrollFiling filing, TaxBanditsReturnId id, IReadOnlyList<string> recordIds, string state)
    {
        try
        {
            var answer = await _client.TransmitAsync(keys, formName, id, recordIds, CancellationToken.None);

            if (answer.Record is not null)
            {
                return Sent(id, S["Sent to the agency through TaxBandits. Its answer is asked for automatically."]);
            }

            // An answer that isn't TaxBandits' own says nothing of the forms.
            if (answer.Body is not null)
            {
                return Failed(
                    id,
                    Messages(filing, answer.ListStatements(state)),
                    answer,
                    answer.StatusCode == HttpStatusCode.PaymentRequired
                        ? S["TaxBandits did not send the forms: the account has too few credits."]
                        : S["TaxBandits did not send the forms and gave no reason (status {0}).", (int)answer.StatusCode]);
            }
        }
        catch (TaxBanditsSignInException exception)
        {
            return Failed(id, [S["TaxBandits refused the keys, so nothing was sent: {0}", exception.Answer]]);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "TaxBandits did not confirm that it sent the forms of filing '{FilingId}'.", filing.ItemId);
        }

        return Sent(id, S["TaxBandits did not confirm that it sent the forms. It is asked again automatically: don't file them another way until it answers."]);
    }

    private List<string> Messages(PayrollFiling filing, IEnumerable<TaxBanditsStatement> statements)
        =>
        [
            .. statements
                .Where(statement => statement.Errors.Count > 0 || statement.IsRejected)
                .Select(statement => S["{0}: {1}", NameOf(filing, statement), statement.Errors.Count > 0 ? string.Join(" ", statement.Errors) : S["rejected without a reason"].Value].Value),
        ];

    private string NameOf(PayrollFiling filing, TaxBanditsStatement statement)
        => filing.People.FirstOrDefault(person => person.ProfileId == statement.ProfileId)?.Name ?? S["Someone no longer in the filing"];

    private static EFileTransportResult Sent(TaxBanditsReturnId id, LocalizedString message)
    {
        var result = new EFileTransportResult { Status = EFileSubmissionStatus.Submitted, ExternalId = id.ToString() };

        result.Messages.Add(message.Value);

        return result;
    }

    private static EFileTransportResult Failed(TaxBanditsReturnId id, List<string> messages, TaxBanditsAnswer answer, LocalizedString otherwise)
        => Failed(id, messages.Count > 0 ? messages : answer.ListErrors() is { Count: > 0 } errors ? [.. errors] : [otherwise.Value]);

    private static EFileTransportResult Failed(TaxBanditsReturnId id, List<string> messages)
    {
        var result = new EFileTransportResult { Status = EFileSubmissionStatus.Failed, ExternalId = id?.ToString() };

        foreach (var message in messages)
        {
            result.Messages.Add(message);
        }

        return result;
    }
}
