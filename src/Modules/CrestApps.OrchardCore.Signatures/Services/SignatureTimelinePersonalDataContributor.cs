using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Signatures.Services;

/// <summary>
/// Erases a person from the timeline entries their signature requests wrote on other records. It runs before the requests
/// themselves are erased, which still say which records those are. The timeline of a record the person signed a document
/// of is left as it is, like the signed request: the result says so.
/// </summary>
internal sealed class SignatureTimelinePersonalDataContributor : IPersonalDataContributor
{
    public const string EntryKind = "SignatureTimelineEntry";

    private readonly SignatureRequestStore _store;
    private readonly ITimelineService _timeline;

    internal readonly IStringLocalizer S;

    public SignatureTimelinePersonalDataContributor(
        SignatureRequestStore store,
        ITimelineService timeline,
        IStringLocalizer<SignatureTimelinePersonalDataContributor> stringLocalizer)
    {
        _store = store;
        _timeline = timeline;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public int Order => -10;

    /// <inheritdoc/>
    public Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var requests = await _store.ListBySignerAsync(context.Subject.Emails, context.Subject.UserIds, cancellationToken);
        var kept = 0;

        foreach (var record in requests.Where(request => !request.Owner.IsEmpty).GroupBy(request => request.Owner))
        {
            if (record.Any(request => request.Status == SignatureRequestStatus.Signed))
            {
                kept++;

                continue;
            }

            var identifiers = record
                .SelectMany(request => new[] { request.Signer.Email, request.Signer.Name })
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(value => value.Length)
                .ToArray();

            var changed = await _timeline.ScrubAsync(record.Key, text => Scrub(context, identifiers, text), cancellationToken);

            for (var entry = 0; entry < changed; entry++)
            {
                context.Result.Count(EntryKind);
            }
        }

        if (kept > 0)
        {
            context.Result.Warnings.Add(S["The timelines of {0} records still name the person as the signer of a document, like the signed documents that were kept.", kept].Value);
        }
    }

    // The subject may know the person by their e-mail address alone, while the entries hold the name they were asked as.
    private static string Scrub(PersonalDataAnonymizeContext context, IReadOnlyList<string> identifiers, string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        foreach (var identifier in identifiers)
        {
            text = text.Replace(identifier, context.ReplacementText ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }

        return context.Scrub(text);
    }
}
