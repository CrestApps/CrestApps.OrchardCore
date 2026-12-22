using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PersonalData;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Erases a person from an agreement: a stored one, or a copy of one another module keeps, such as the agreement a proposal
/// offers. Its prices, hours, days and lines stay.
/// </summary>
public sealed class AgreementPersonalDataEraser
{
    private readonly IEnumerable<IAgreementPartPersonalData> _parts;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementPersonalDataEraser"/> class.
    /// </summary>
    /// <param name="parts">What knows the personal data in the terms modules keep on agreements.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AgreementPersonalDataEraser(IEnumerable<IAgreementPartPersonalData> parts, IStringLocalizer<AgreementPersonalDataEraser> stringLocalizer)
    {
        _parts = parts;
        S = stringLocalizer;
    }

    /// <summary>
    /// Removes the person from an agreement, without saving it.
    /// </summary>
    /// <param name="agreement">The agreement, or a copy of it.</param>
    /// <param name="context">The erasure.</param>
    public void Erase(Agreement agreement, PersonalDataAnonymizeContext context)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(context);

        var isOwn = IsOwn(agreement, context.Subject);

        agreement.Name = context.Scrub(agreement.Name) is { Length: > 0 } name
            ? name
            : string.IsNullOrEmpty(agreement.Number) ? S["Agreement"].Value : S["Agreement {0}", agreement.Number].Value;
        agreement.Notes = isOwn ? null : context.Scrub(agreement.Notes);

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
            ErasePartsOf(properties, context, isOwn);
            agreement.Properties = JsonSerializer.Deserialize<Dictionary<string, object>>(properties) ?? [];
        }
    }

    /// <summary>
    /// Finds where the parts modules keep on an agreement hold personal data: each value an erasure of the person, or of
    /// whoever a part names, changes. The rest of the parts is what was agreed.
    /// </summary>
    /// <param name="agreement">The agreement; it isn't changed.</param>
    /// <param name="name">The name of the person, or <see langword="null"/>.</param>
    /// <param name="email">Their e-mail address, or <see langword="null"/>.</param>
    /// <returns>The places, as JSON pointers into the agreement's <c>Properties</c>, sorted.</returns>
    public IReadOnlyList<string> FindPersonalPaths(Agreement agreement, string name, string email)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (agreement.Properties is not { Count: > 0 } stored || JsonSerializer.SerializeToNode(stored) is not JsonObject properties)
        {
            return [];
        }

        var subject = new PersonalDataSubject(email: email);
        subject.AddName(name);
        ForEachPart(properties, subject, (known, part) => known.Identify(part, subject), isOwn: true);

        var erased = (JsonObject)properties.DeepClone();
        ErasePartsOf(erased, new PersonalDataAnonymizeContext(subject, "\u0001", new PersonalDataAnonymizeResult()), isOwn: true);

        var paths = new SortedSet<string>(StringComparer.Ordinal);
        AddDifferences(properties, erased, string.Empty, paths);

        return [.. paths];
    }

    // A value, or a list that got shorter, differs as a whole. A name that is in only one of the two objects does too.
    private static void AddDifferences(JsonNode before, JsonNode after, string path, SortedSet<string> paths)
    {
        if (before is JsonObject was && after is JsonObject now)
        {
            foreach (var name in was.Select(property => property.Key).Union(now.Select(property => property.Key), StringComparer.Ordinal))
            {
                AddDifferences(was[name], now[name], path + "/" + name.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal), paths);
            }
        }
        else if (before is JsonArray first && after is JsonArray second && first.Count == second.Count)
        {
            for (var i = 0; i < first.Count; i++)
            {
                AddDifferences(first[i], second[i], path + "/" + i.ToString(CultureInfo.InvariantCulture), paths);
            }
        }
        else if (!JsonNode.DeepEquals(before, after))
        {
            paths.Add(path);
        }
    }

    internal void ErasePartsOf(JsonObject properties, PersonalDataAnonymizeContext context, bool isOwn)
    {
        ForEachPart(properties, context.Subject, (known, part) => known.Erase(part, context), isOwn);
        context.Subject.ScrubJson(properties, context.ReplacementText);
    }

    internal void ForEachPart(JsonObject properties, PersonalDataSubject subject, Action<IAgreementPartPersonalData, JsonObject> act, bool isOwn = false)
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
    internal static bool IsOwn(Agreement agreement, PersonalDataSubject subject)
        => !string.IsNullOrEmpty(agreement.AccountId)
            && subject.Parties.Any(party => string.Equals(party.Kind, PartyKinds.Account, StringComparison.OrdinalIgnoreCase) && string.Equals(party.Id, agreement.AccountId, StringComparison.Ordinal));
}
