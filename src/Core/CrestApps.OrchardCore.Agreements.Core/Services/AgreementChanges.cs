using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Keeps what a change of an agreement's terms must leave behind, however the change is made (the editor, a tool, a
/// recipe or an amendment): the periods that ended before it are closed with the terms they had, and an amendment says
/// what changed. The store calls it when it saves an agreement.
/// </summary>
internal sealed class AgreementChanges
{
    private static readonly JsonSerializerOptions _json = new() { Converters = { new JsonStringEnumConverter() } };

    // What moves on its own or is told in another way; everything else is a term of the agreement.
    private static readonly string[] _bookkeeping =
    [
        nameof(Agreement.ItemId),
        nameof(Agreement.Number),
        nameof(Agreement.Status),
        nameof(Agreement.CreatedUtc),
        nameof(Agreement.ModifiedUtc),
        nameof(Agreement.SignedUtc),
        nameof(Agreement.CanceledUtc),
        nameof(Agreement.Suspensions),
        nameof(Agreement.HoursWarnings),
        nameof(Agreement.EntitlementWarnings),
        nameof(Agreement.ExpiringNotifiedUtc),
        nameof(Agreement.ClosedPeriods),
        nameof(Agreement.PeriodsSettled),
        nameof(Agreement.VersionNumber),
        nameof(Agreement.ParentAgreementId),
        nameof(Agreement.RenewedById),
    ];

    // Terms of the agreement that aren't worth an amendment when nothing else changed.
    private static readonly string[] _notes =
    [
        nameof(Agreement.Name),
        nameof(Agreement.Notes),
        nameof(Agreement.ExpiringNoticeDays),
    ];

    private readonly ICatalogManager<AgreementAmendment> _amendments;
    private readonly AgreementPeriodCloser _closer;
    private readonly AgreementNotices _notices;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IStringLocalizer S;

    private (string Reason, DateOnly? EffectiveDate)? _stated;

    public AgreementChanges(
        ICatalogManager<AgreementAmendment> amendments,
        AgreementPeriodCloser closer,
        AgreementNotices notices,
        ISession session,
        IClock clock,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AgreementChanges> stringLocalizer)
    {
        _amendments = amendments;
        _closer = closer;
        _notices = notices;
        _session = session;
        _clock = clock;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <summary>
    /// Says why the next save changes the agreement, and from when. That save always leaves an amendment.
    /// </summary>
    /// <param name="reason">Why.</param>
    /// <param name="effectiveDate">The day it takes effect; <see langword="null"/> for today.</param>
    public void State(string reason, DateOnly? effectiveDate)
        => _stated = (reason, effectiveDate);

    /// <summary>
    /// Keeps what a save changes.
    /// </summary>
    /// <param name="before">The agreement as it was read.</param>
    /// <param name="agreement">The agreement as it is saved.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public async Task KeepAsync(Agreement before, Agreement agreement, CancellationToken cancellationToken = default)
    {
        var stated = _stated;
        _stated = null;

        // A draft binds nobody: its terms are still being written.
        if (before.Status is AgreementStatus.Draft or AgreementStatus.PendingSignature)
        {
            return;
        }

        var (from, to) = (TermsOf(before), TermsOf(agreement));
        var (was, now) = (Filled(from) as JsonObject ?? new JsonObject(), Filled(to) as JsonObject ?? new JsonObject());
        var changed = now.Select(pair => pair.Key).Union(was.Select(pair => pair.Key)).Where(name => !JsonNode.DeepEquals(was[name], now[name])).ToList();

        if (stated is null && changed.TrueForAll(name => _notes.Contains(name, StringComparer.Ordinal)))
        {
            return;
        }

        // The periods that are over keep the terms they had, though the days that wait for late work aren't over.
        var closed = await _closer.CloseAsync(agreement, before, AgreementPeriods.DayOf(before, _clock.UtcNow).AddDays(-1), cancellationToken);
        await _notices.AddClosedAsync(agreement, closed, cancellationToken);

        var user = _httpContextAccessor.HttpContext?.User;
        var amendment = await _amendments.NewAsync(cancellationToken: cancellationToken);
        amendment.AgreementId = agreement.ItemId;
        amendment.AgreementNumber = agreement.Number;
        amendment.Sequence = 1 + (await _session.QueryIndex<AgreementAmendmentIndex>(index => index.AgreementId == agreement.ItemId, collection: AgreementsConstants.CollectionName).ListAsync(cancellationToken))
            .Select(index => index.Sequence)
            .DefaultIfEmpty()
            .Max();
        amendment.EffectiveDate = stated?.EffectiveDate ?? AgreementPeriods.DayOf(agreement, _clock.UtcNow);
        amendment.Reason = stated?.Reason ?? S["Changed without a reason given."];
        amendment.Changes = [.. changed.SelectMany(name => Describe(name, was[name], now[name]))];
        amendment.Before = from.ToJsonString();
        amendment.After = to.ToJsonString();
        amendment.UserId = user?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        amendment.UserName = user?.Identity?.Name;
        amendment.CreatedUtc = _clock.UtcNow;

        await _amendments.CreateAsync(amendment, cancellationToken);
        await _notices.AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.Amended, AgreementId = agreement.ItemId, RelatedId = amendment.ItemId }, cancellationToken);
    }

    // What a node says without what is empty, so a save that writes an empty value where there was none changes nothing.
    private static JsonNode Filled(JsonNode node)
    {
        switch (node)
        {
            case JsonObject item:
                var kept = new JsonObject();

                foreach (var (name, value) in item)
                {
                    if (Filled(value) is { } filled)
                    {
                        kept[name] = filled;
                    }
                }

                return kept.Count == 0 ? null : kept;
            case JsonArray { Count: > 0 } list:
                return new JsonArray([.. list.Select(Filled)]);
            case JsonValue value when !(value.TryGetValue<string>(out var text) && text.Length == 0
                || value.TryGetValue<bool>(out var flag) && !flag
                || value.TryGetValue<decimal>(out var number) && number == 0):
                return value.DeepClone();
            default:
                return null;
        }
    }

    // What changed of a term, down to the values that differ: "Entitlements: Support: Amount: 10 hours → 20 hours".
    private static IEnumerable<string> Describe(string path, JsonNode from, JsonNode to)
    {
        if (JsonNode.DeepEquals(from, to))
        {
            return [];
        }

        if (from is JsonObject before && to is JsonObject after)
        {
            var inHours = after[nameof(AgreementEntitlement.Kind)] is JsonValue kind && Text(kind) == nameof(EntitlementKind.Hours);

            return after.Select(pair => pair.Key).Union(before.Select(pair => pair.Key))
                .SelectMany(name => inHours && name == nameof(AgreementEntitlement.Amount) && !JsonNode.DeepEquals(before[name], after[name])
                    ? [$"{path}: {name}: {Hours(before[name])} → {Hours(after[name])}"]
                    : Describe(path + ": " + name, before[name], after[name]));
        }

        // Entitlements, lines and milestones are followed by their ids.
        if (ItemsOf(from) is { } earlier && ItemsOf(to) is { } later && (earlier.Count > 0 || later.Count > 0))
        {
            return
            [
                .. later.SelectMany(item => earlier.TryGetValue(item.Key, out var was)
                    ? Describe($"{path}: {LabelOf(item.Value)}", was, item.Value)
                    : [$"{path}: {LabelOf(item.Value)} added"]),
                .. earlier.Where(item => !later.ContainsKey(item.Key)).Select(item => $"{path}: {LabelOf(item.Value)} removed"),
            ];
        }

        return [$"{path}: {Text(from)} → {Text(to)}"];
    }

    // The items of a list by their ids; null when the node isn't a list whose items all have one.
    private static Dictionary<string, JsonObject> ItemsOf(JsonNode node)
    {
        if (node is not null and not JsonArray)
        {
            return null;
        }

        var items = new Dictionary<string, JsonObject>(StringComparer.Ordinal);

        foreach (var item in node as JsonArray ?? [])
        {
            if (item is not JsonObject value || value["Id"] is not JsonValue id || !items.TryAdd(Text(id), value))
            {
                return null;
            }
        }

        return items;
    }

    private static string LabelOf(JsonObject item)
        => new[] { "Name", "Description", "Kind" }.Select(name => item[name]).Where(value => value is JsonValue).Select(Text).FirstOrDefault(text => text.Length > 0) ?? Text(item["Id"]);

    private static string Hours(JsonNode minutes)
        => minutes is JsonValue value && value.TryGetValue<decimal>(out var amount)
            ? string.Create(CultureInfo.InvariantCulture, $"{amount / 60:0.##} hours")
            : Text(minutes);

    private static string Text(JsonNode node)
        => node switch
        {
            null => "none",
            JsonArray { Count: 0 } => "none",
            JsonArray list when list.All(item => item is JsonValue) => string.Join(", ", list.Select(Text)),
            JsonValue value when value.TryGetValue<string>(out var text) => text,
            _ => node.ToJsonString(),
        };

    // An agreement's terms: what it says, without its bookkeeping. A purchase is a top-up, told as one, and what the
    // top-ups keep of their failures is bookkeeping too.
    private static JsonObject TermsOf(Agreement agreement)
    {
        var node = JsonSerializer.SerializeToNode(agreement, _json).AsObject();

        foreach (var name in _bookkeeping)
        {
            node.Remove(name);
        }

        foreach (var entitlement in node[nameof(Agreement.Entitlements)] as JsonArray ?? [])
        {
            (entitlement as JsonObject)?.Remove(nameof(AgreementEntitlement.Purchases));
        }

        // How far a milestone is billed isn't a term, what it asks and when is.
        foreach (var milestone in node[nameof(Agreement.Milestones)] as JsonArray ?? [])
        {
            (milestone as JsonObject)?.Remove(nameof(AgreementMilestone.Status));
            (milestone as JsonObject)?.Remove(nameof(AgreementMilestone.BillableItemId));
        }

        if (node[nameof(ExtensibleEntity.Properties)] is JsonObject properties)
        {
            properties.Remove(nameof(AgreementTopUpState));

            if (properties.Count == 0)
            {
                node.Remove(nameof(ExtensibleEntity.Properties));
            }
        }

        return node;
    }
}
