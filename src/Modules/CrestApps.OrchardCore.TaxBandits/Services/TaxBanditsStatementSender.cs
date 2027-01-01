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
    /// Saves the forms with TaxBandits and has them sent. Nothing goes out unless every form was saved.
    /// </summary>
    /// <param name="keys">The keys of the account.</param>
    /// <param name="formName">The form as TaxBandits names it.</param>
    /// <param name="filing">The filing.</param>
    /// <param name="content">The forms, without the tax ids.</param>
    /// <param name="held">What TaxBandits holds from an earlier attempt, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What happened.</returns>
    public async Task<EFileTransportResult> SendAsync(TaxBanditsKeys keys, string formName, PayrollFiling filing, JsonObject content, TaxBanditsReturnId held, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filing);
        ArgumentNullException.ThrowIfNull(content);

        string submissionId;
        IReadOnlyList<string> recordIds;
        var kept = 0;

        try
        {
            var records = content["ReturnData"].AsArray();

            foreach (var record in records.OfType<JsonObject>())
            {
                var recipient = await _recipients.GetAsync(TaxBanditsAnswer.Text(record, "SequenceId"), cancellationToken);

                var (person, field) = formName == TaxBanditsForms.FormW2 ? ("Employee", "SSN") : ("Recipient", "TIN");

                record[person][field] = TaxBanditsText.Digits(recipient.TaxId) is { Length: > 0 } digits ? digits : null;
            }

            TaxBanditsAnswer answer = null;

            if (held is not null)
            {
                var earlier = (await _client.GetStatusAsync(keys, formName, held, cancellationToken)).ListStatements().Where(statement => statement.ProfileId is not null && statement.RecordId is not null).ToList();

                if (earlier.Count > 0)
                {
                    kept = Continue(content, records, held, earlier);

                    if (records.Count == 0)
                    {
                        // Every form is with the agency already: only its answer is missing.
                        return Sent(held, S["The forms were sent before. Their answer is asked for automatically."]);
                    }

                    answer = await _client.SaveAsync(keys, formName, content, isUpdate: true, cancellationToken);
                }
            }

            answer ??= await _client.SaveAsync(keys, formName, content, isUpdate: false, cancellationToken);

            var saved = answer.ListStatements();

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

        var result = await TransmitAsync(keys, formName, filing, new TaxBanditsReturnId(submissionId), recordIds);

        if (kept > 0)
        {
            result.Messages.Add(S.Plural(
                kept,
                "1 form is with the agency already and wasn't sent again. If something on it changed, it needs a corrected form: file that on the TaxBandits site.",
                "{0} forms are with the agency already and weren't sent again. If something on one of them changed, it needs a corrected form: file that on the TaxBandits site."));
        }

        return result;
    }

    /// <summary>
    /// Asks for the answers. They count once no form is waiting.
    /// </summary>
    /// <param name="keys">The keys of the account.</param>
    /// <param name="formName">The form as TaxBandits names it.</param>
    /// <param name="filing">The filing.</param>
    /// <param name="id">The forms at TaxBandits.</param>
    /// <param name="sentUtc">When they were sent.</param>
    /// <param name="unsentAfter">How long a form that was sent may still show as only saved.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Where the forms stand.</returns>
    public async Task<EFileTransportResult> CheckAsync(TaxBanditsKeys keys, string formName, PayrollFiling filing, TaxBanditsReturnId id, DateTime? sentUtc, TimeSpan unsentAfter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filing);

        var people = filing.People.Select(person => person.ProfileId).ToHashSet(StringComparer.Ordinal);

        // A form of someone no longer in the filing says nothing of it.
        var statements = (await _client.GetStatusAsync(keys, formName, id, cancellationToken)).ListStatements()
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

        return result;
    }

    // Keeps the forms that may be sent, each in place of the one TaxBandits holds, and counts the ones the agency has.
    private static int Continue(JsonObject content, JsonArray records, TaxBanditsReturnId held, List<TaxBanditsStatement> earlier)
    {
        var all = records.Count;

        content["SubmissionManifest"]["SubmissionId"] = held.SubmissionId;

        foreach (var record in records.OfType<JsonObject>().ToList())
        {
            if (earlier.FirstOrDefault(statement => statement.ProfileId == TaxBanditsAnswer.Text(record, "SequenceId")) is not { } statement)
            {
                continue;
            }

            if (statement.CanBeSent)
            {
                record["RecordId"] = statement.RecordId;
            }
            else
            {
                records.Remove(record);
            }
        }

        return all - records.Count;
    }

    // From here on the forms may reach the agency, so the call isn't cancelled, and an answer that didn't come counts as
    // sent: it is asked for later, and never sent twice.
    private async Task<EFileTransportResult> TransmitAsync(TaxBanditsKeys keys, string formName, PayrollFiling filing, TaxBanditsReturnId id, IReadOnlyList<string> recordIds)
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
                    Messages(filing, answer.ListStatements()),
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
