using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PersonalData;
using Microsoft.Extensions.Localization;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Exports what agreements and their amendments say of a person and, on erasure, removes it: the contact, phone, e-mail,
/// address and access notes in the terms modules keep on them (<see cref="IAgreementPartPersonalData"/>), and the person
/// wherever a name, a note or an amendment's text mentions them.
/// </summary>
/// <remarks>
/// An agreement is the person's when the contact in its terms, now or before any of its amendments, has their e-mail or
/// phone, or when the request says that its account is theirs (<see cref="PersonalDataSubject.Parties"/>). The accounts a
/// person only acts for are businesses': being a member of one never makes its agreements the person's. All the terms of
/// an agreement with the person's own account are theirs, whoever its contact is. The agreement stays, with its prices, hours, days and status, and so do signed documents, which prove what was agreed.
/// </remarks>
internal sealed class AgreementPersonalDataContributor : IPersonalDataContributor
{
    /// <summary>
    /// The kind of an exported or erased amendment.
    /// </summary>
    public const string AmendmentRecordKind = "AgreementAmendment";

    // How many documents are read at a time.
    private const int BatchSize = 100;

    private readonly ISession _session;
    private readonly AgreementStore _agreements;
    private readonly AgreementAmendmentStore _amendments;
    private readonly IEnumerable<IAgreementPartPersonalData> _parts;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementPersonalDataContributor"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="agreements">The agreements.</param>
    /// <param name="amendments">The amendments.</param>
    /// <param name="parts">What knows the personal data in the terms modules keep on agreements.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AgreementPersonalDataContributor(
        ISession session,
        AgreementStore agreements,
        AgreementAmendmentStore amendments,
        IEnumerable<IAgreementPartPersonalData> parts,
        IStringLocalizer<AgreementPersonalDataContributor> stringLocalizer)
    {
        _session = session;
        _agreements = agreements;
        _amendments = amendments;
        _parts = parts;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task IdentifyAsync(PersonalDataSubject subject, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subject);

        foreach (var agreement in await FindAgreementsAsync(subject, cancellationToken))
        {
            ForEachPart(PropertiesOf(agreement), subject, (known, part) => known.Identify(part, subject));
        }

        foreach (var amendment in await FindAmendmentsAsync(subject, [], cancellationToken))
        {
            ForEachPart(PropertiesOf(Parse(amendment.Before)), subject, (known, part) => known.Identify(part, subject));
            ForEachPart(PropertiesOf(Parse(amendment.After)), subject, (known, part) => known.Identify(part, subject));
        }
    }

    /// <inheritdoc/>
    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var agreements = await FindAgreementsAsync(context.Subject, cancellationToken);
        var own = OwnIds(agreements, context.Subject);

        foreach (var agreement in agreements)
        {
            var record = context.Add(AgreementsConstants.RecordKind, agreement.ItemId, agreement.Name, agreement.CreatedUtc);
            record.Fields[nameof(Agreement.Number)] = agreement.Number;
            record.Fields[nameof(Agreement.Status)] = agreement.Status.ToString();
            record.Fields[nameof(Agreement.StartDate)] = agreement.StartDate.ToString("O");
            record.Fields[nameof(Agreement.EndDate)] = agreement.EndDate?.ToString("O");

            if (own.Contains(agreement.ItemId) || context.Subject.IsMentionedIn(agreement.Notes))
            {
                record.Fields[nameof(Agreement.Notes)] = agreement.Notes;
            }

            ForEachPart(PropertiesOf(agreement), context.Subject, (known, part) => known.Export(part, record), own.Contains(agreement.ItemId));
        }

        foreach (var amendment in await FindAmendmentsAsync(context.Subject, own, cancellationToken))
        {
            var record = context.Add(AmendmentRecordKind, amendment.ItemId, amendment.AgreementNumber, amendment.CreatedUtc);
            record.Fields[nameof(AgreementAmendment.Reason)] = amendment.Reason;
            record.Fields[nameof(AgreementAmendment.EffectiveDate)] = amendment.EffectiveDate.ToString("O");

            // The terms after it are the terms before the next one, or the agreement's own.
            ForEachPart(PropertiesOf(Parse(amendment.Before)), context.Subject, (known, part) => known.Export(part, record), own.Contains(amendment.AgreementId));
        }
    }

    /// <inheritdoc/>
    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Found before anything changes: an agreement leads to its amendments, and the other way around.
        var agreements = await FindAgreementsAsync(context.Subject, cancellationToken);
        var own = OwnIds(agreements, context.Subject);
        var amendments = await FindAmendmentsAsync(context.Subject, own, cancellationToken);

        foreach (var amendment in amendments)
        {
            amendment.Before = Erase(amendment.Before, context, own.Contains(amendment.AgreementId));
            amendment.After = Erase(amendment.After, context, own.Contains(amendment.AgreementId));
            amendment.Reason = context.Scrub(amendment.Reason);
            amendment.Changes = [.. (amendment.Changes ?? []).Select(context.Scrub)];

            if (context.Subject.IsUser(amendment.UserId))
            {
                amendment.UserName = context.ReplaceName(amendment.UserName);
            }

            await _amendments.UpdateAsync(amendment, cancellationToken);
            context.Result.Count(AmendmentRecordKind);
        }

        foreach (var agreement in agreements)
        {
            agreement.Name = context.Scrub(agreement.Name) is { Length: > 0 } name ? name : S["Agreement {0}", agreement.Number].Value;
            agreement.Notes = own.Contains(agreement.ItemId) ? null : context.Scrub(agreement.Notes);

            foreach (var line in agreement.Additions ?? [])
            {
                line.Description = context.Scrub(line.Description);
            }

            foreach (var entitlement in agreement.Entitlements ?? [])
            {
                entitlement.Name = context.Scrub(entitlement.Name);
            }

            if (agreement.Properties is { } stored && JsonSerializer.SerializeToNode(stored) is JsonObject properties)
            {
                ErasePartsOf(properties, context, own.Contains(agreement.ItemId));
                agreement.Properties = JsonSerializer.Deserialize<Dictionary<string, object>>(properties) ?? [];
            }

            // Not a change of its terms: an amendment would keep the very data that is erased.
            await _agreements.UpdateShapeAsync(agreement, cancellationToken);
            context.Result.Count(AgreementsConstants.RecordKind);
        }

        if (agreements.Count > 0)
        {
            context.Result.Warnings.Add(S["The prices, hours, days and status of the person's agreements were kept, and so were their signed documents: they prove what was agreed."].Value);
        }
    }

    private string Erase(string terms, PersonalDataAnonymizeContext context, bool isOwn)
    {
        if (Parse(terms) is not { } node)
        {
            // Terms that can't be read can't be checked for the person either.
            return string.IsNullOrEmpty(terms) || !isOwn && !context.Subject.IsMentionedIn(terms) ? terms : null;
        }

        if (PropertiesOf(node) is { } properties)
        {
            ErasePartsOf(properties, context, isOwn);
        }

        if (isOwn)
        {
            node.Remove(nameof(Agreement.Notes));
        }

        context.Subject.ScrubJson(node, context.ReplacementText);

        return node.ToJsonString();
    }

    private void ErasePartsOf(JsonObject properties, PersonalDataAnonymizeContext context, bool isOwn)
    {
        ForEachPart(properties, context.Subject, (known, part) => known.Erase(part, context), isOwn);
        context.Subject.ScrubJson(properties, context.ReplacementText);
    }

    private void ForEachPart(JsonObject properties, PersonalDataSubject subject, Action<IAgreementPartPersonalData, JsonObject> act, bool isOwn = false)
    {
        foreach (var known in _parts)
        {
            if (properties?[known.PartName] is JsonObject part && (isOwn || known.IsAbout(part, subject)))
            {
                act(known, part);
            }
        }
    }

    // An account is the person's own only when the request says so.
    private static bool IsOwn(Agreement agreement, PersonalDataSubject subject)
        => !string.IsNullOrEmpty(agreement.AccountId)
            && subject.Parties.Any(party => string.Equals(party.Kind, PartyKinds.Account, StringComparison.OrdinalIgnoreCase) && string.Equals(party.Id, agreement.AccountId, StringComparison.Ordinal));

    private static HashSet<string> OwnIds(IEnumerable<Agreement> agreements, PersonalDataSubject subject)
        => agreements.Where(agreement => IsOwn(agreement, subject)).Select(agreement => agreement.ItemId).ToHashSet(StringComparer.Ordinal);

    private bool IsAbout(JsonObject properties, PersonalDataSubject subject)
        => properties is not null && _parts.Any(known => properties[known.PartName] is JsonObject part && known.IsAbout(part, subject));

    private bool IsAbout(AgreementAmendment amendment, PersonalDataSubject subject)
        => subject.IsUser(amendment.UserId)
            || subject.IsMentionedIn(amendment.Reason)
            || (amendment.Changes ?? []).Exists(subject.IsMentionedIn)
            || IsAboutTerms(amendment.Before, subject)
            || IsAboutTerms(amendment.After, subject);

    private bool IsAboutTerms(string terms, PersonalDataSubject subject)
        => !string.IsNullOrEmpty(terms) && (subject.IsMentionedIn(terms) || IsAbout(PropertiesOf(Parse(terms)), subject));

    private Task<List<Agreement>> FindAgreementsAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
        => FindAsync<Agreement, AgreementIndex>(
            (ids, token) => _session.Query<Agreement, AgreementIndex>(index => index.ItemId.IsIn(ids), collection: AgreementsConstants.CollectionName).ListAsync(token),
            index => index.ItemId,
            agreement => IsOwn(agreement, subject)
                || subject.IsMentionedIn(agreement.Name)
                || subject.IsMentionedIn(agreement.Notes)
                || (agreement.Additions ?? []).Exists(line => subject.IsMentionedIn(line.Description))
                || IsAbout(PropertiesOf(agreement), subject),
            cancellationToken);

    private Task<List<AgreementAmendment>> FindAmendmentsAsync(PersonalDataSubject subject, HashSet<string> own, CancellationToken cancellationToken)
        => FindAsync<AgreementAmendment, AgreementAmendmentIndex>(
            (ids, token) => _session.Query<AgreementAmendment, AgreementAmendmentIndex>(index => index.ItemId.IsIn(ids), collection: AgreementsConstants.CollectionName).ListAsync(token),
            index => index.ItemId,
            amendment => own.Contains(amendment.AgreementId) || IsAbout(amendment, subject),
            cancellationToken);

    // Nothing indexes who the terms of other modules are about, so every document is read, a batch at a time. Privacy
    // requests are rare, and the ones that don't match are let go at once.
    private async Task<List<TDocument>> FindAsync<TDocument, TIndex>(
        Func<string[], CancellationToken, Task<IReadOnlyList<TDocument>>> readAsync,
        Func<TIndex, string> idOf,
        Func<TDocument, bool> matches,
        CancellationToken cancellationToken)
        where TDocument : class
        where TIndex : class, global::YesSql.Indexes.IIndex
    {
        await _session.FlushAsync(cancellationToken);

        var ids = (await _session.QueryIndex<TIndex>(collection: AgreementsConstants.CollectionName).ListAsync(cancellationToken)).Select(idOf).Distinct(StringComparer.Ordinal).ToList();
        var found = new List<TDocument>();

        foreach (var batch in ids.Chunk(BatchSize))
        {
            foreach (var document in await readAsync(batch, cancellationToken))
            {
                if (matches(document))
                {
                    found.Add(document);
                }
                else
                {
                    _session.Detach(document, AgreementsConstants.CollectionName);
                }
            }
        }

        return found;
    }

    private static JsonObject PropertiesOf(Agreement agreement)
        => agreement.Properties is { } properties ? JsonSerializer.SerializeToNode(properties) as JsonObject : null;

    private static JsonObject PropertiesOf(JsonNode terms)
        => terms?[nameof(ExtensibleEntity.Properties)] as JsonObject;

    private static JsonObject Parse(string terms)
    {
        if (string.IsNullOrEmpty(terms))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(terms) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
