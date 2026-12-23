using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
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
using Microsoft.Extensions.Logging;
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
        nameof(Agreement.LateWorkUntil),
        nameof(Agreement.LateAdjustments),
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
    private readonly IEnumerable<IAgreementPartDescriber> _describers;
    private readonly ILogger _logger;
    private readonly IStringLocalizer S;

    private (string Reason, DateOnly? EffectiveDate)? _stated;
    private ClaimsPrincipal _user;
    private int _bySite;

    public AgreementChanges(
        ICatalogManager<AgreementAmendment> amendments,
        AgreementPeriodCloser closer,
        AgreementNotices notices,
        ISession session,
        IClock clock,
        IHttpContextAccessor httpContextAccessor,
        IEnumerable<IAgreementPartDescriber> describers,
        ILogger<AgreementChanges> logger,
        IStringLocalizer<AgreementChanges> stringLocalizer)
    {
        _amendments = amendments;
        _closer = closer;
        _notices = notices;
        _session = session;
        _clock = clock;
        _httpContextAccessor = httpContextAccessor;
        _describers = describers;
        _logger = logger;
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
    /// Says who the changes are made for when no request does, as an import that runs in the background.
    /// </summary>
    /// <param name="user">The user, or <see langword="null"/> when they are gone: then the changes are made for nobody, who may
    /// do nothing that needs a permission.</param>
    public void ActFor(ClaimsPrincipal user)
        => _user = user ?? Nobody();

    /// <summary>
    /// Says that the site itself makes the changes, until what this returns is disposed.
    /// </summary>
    /// <returns>What ends it.</returns>
    public IDisposable ActAsSite()
    {
        _bySite++;

        return new SiteActs(this);
    }

    /// <summary>
    /// Says that the site itself makes the changes when nobody is signed in: what runs then, such as a workflow or the recipe a
    /// site is set up from, was set up by someone who may.
    /// </summary>
    /// <returns>What ends it, or <see langword="null"/> when someone is signed in, who then makes them.</returns>
    public IDisposable ActAsSiteUnlessSignedIn()
        => _httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated == true ? null : ActAsSite();

    private static ClaimsPrincipal Nobody()
        => new(new ClaimsIdentity());

    /// <summary>
    /// Describes a change for the modules that check it, before it is saved.
    /// </summary>
    /// <param name="before">The agreement as it was read, or <see langword="null"/> for one that comes into force.</param>
    /// <param name="agreement">The agreement as it would be saved.</param>
    /// <returns>The change.</returns>
    public AgreementChange Of(Agreement before, Agreement agreement)
        => new(before, agreement, _stated?.EffectiveDate, _user ?? _httpContextAccessor.HttpContext?.User ?? Nobody(), _bySite > 0, cancellationToken => LookAheadAsync(before, agreement, cancellationToken));

    // Copies of the agreement without and with the change, both closed until today: what KeepAsync would keep, and then what
    // the hourly task would close.
    private async Task<AgreementChangeOutcome> LookAheadAsync(Agreement before, Agreement agreement, CancellationToken cancellationToken)
    {
        var outcome = new AgreementChangeOutcome { After = CopyOf(agreement) };
        var today = AgreementPeriods.DayOf(agreement, _clock.UtcNow);

        if (before is not null)
        {
            outcome.Before = CopyOf(before);

            if (_stated is not null || !ChangesOnlyNotes(Compare(before, agreement).Changed))
            {
                await CloseAsync(CopyOf(before), outcome.After, cancellationToken);
                GoOnUntilItsEnd(before, outcome.After, today);
                outcome.Amendment = new AgreementAmendment
                {
                    AgreementId = agreement.ItemId,
                    Sequence = int.MaxValue,
                    EffectiveDate = _stated?.EffectiveDate ?? today,
                    Before = TermsOf(before).ToJsonString(),
                    After = TermsOf(agreement).ToJsonString(),
                };
            }

            await _closer.CloseUntilAsync(outcome.Before, today, null, cancellationToken);
        }

        await _closer.CloseUntilAsync(outcome.After, today, outcome.Amendment, cancellationToken);

        return outcome;
    }

    // Another end: its last period may be another one now, and one that expired and runs longer is in force again, which is
    // what is told.
    private static bool GoOnUntilItsEnd(Agreement before, Agreement agreement, DateOnly today)
    {
        if (before.EndDate == agreement.EndDate)
        {
            return false;
        }

        agreement.PeriodsSettled = false;
        agreement.LateWorkUntil = null;

        if (agreement.Status != AgreementStatus.Expired || !string.IsNullOrEmpty(agreement.RenewedById) || agreement.EndDate < today)
        {
            return false;
        }

        agreement.Status = AgreementStatus.Active;

        return true;
    }

    /// <summary>
    /// Checks what <see cref="State"/> said, by the names of <see cref="AgreementAmendment"/>.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <returns>What is wrong, or nothing.</returns>
    public IEnumerable<ValidationResult> ValidateStated(Agreement agreement)
    {
        if (_stated is not { } stated)
        {
            yield break;
        }

        // The terms are the agreement's from the save on, so none can wait for a later day.
        if (stated.EffectiveDate > AgreementPeriods.DayOf(agreement, _clock.UtcNow))
        {
            yield return new ValidationResult(S["A change takes effect today or earlier. Make one that takes effect later on that day."], [nameof(AgreementAmendment.EffectiveDate)]);
        }

        if (string.IsNullOrWhiteSpace(stated.Reason))
        {
            yield return new ValidationResult(S["Say why the agreement changes."], [nameof(AgreementAmendment.Reason)]);
        }
    }

    /// <summary>
    /// Says that the next save turns off the agreement's automatic renewal, because its renewal was canceled.
    /// </summary>
    /// <param name="renewalNumber">The renewal's number.</param>
    public void StateRenewalCanceled(string renewalNumber)
        => State(S["Its renewal {0} was canceled before it started, so it no longer renews on its own.", renewalNumber], null);

    /// <summary>
    /// Takes back what <see cref="State"/> said, when the change isn't saved after all.
    /// </summary>
    public void Unstate()
        => _stated = null;

    /// <summary>
    /// Gives a text that changes when someone changes an agreement's terms or status, and not when the hourly task only
    /// keeps its books. The editor posts it, so a form that shows outdated terms is refused.
    /// </summary>
    /// <param name="agreement">The agreement as it is stored.</param>
    /// <returns>The text.</returns>
    public static string VersionOf(Agreement agreement)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(agreement.Status + "|" + Filled(TermsOf(agreement))?.ToJsonString())));
    }

    /// <summary>
    /// Tells whether a change can be saved: the periods it closes need the usage of every provider, which can fail. What
    /// fails is logged. Nothing is changed.
    /// </summary>
    /// <param name="before">The agreement as it was read.</param>
    /// <param name="agreement">The agreement as it would be saved.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether it can.</returns>
    public async Task<bool> CanKeepAsync(Agreement before, Agreement agreement, CancellationToken cancellationToken = default)
    {
        if (before.Status is AgreementStatus.Draft or AgreementStatus.PendingSignature || _stated is null && ChangesOnlyNotes(Compare(before, agreement).Changed))
        {
            return true;
        }

        try
        {
            await CloseAsync(CopyOf(before), CopyOf(agreement), cancellationToken);

            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "The usage of the agreement {AgreementId} couldn't be read, so a change of its terms is refused.", agreement.ItemId);

            return false;
        }
    }

    private static Agreement CopyOf(Agreement agreement)
        => JsonSerializer.Deserialize<Agreement>(JsonSerializer.Serialize(agreement));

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
        var (was, now, changed) = Compare(before, agreement);

        if (stated is null && ChangesOnlyNotes(changed))
        {
            return;
        }

        await _notices.AddClosedAsync(agreement, await CloseAsync(before, agreement, cancellationToken), cancellationToken);

        if (GoOnUntilItsEnd(before, agreement, AgreementPeriods.DayOf(agreement, _clock.UtcNow)))
        {
            await _notices.AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.StatusChanged, AgreementId = agreement.ItemId, From = AgreementStatus.Expired, To = AgreementStatus.Active }, cancellationToken);
        }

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
        amendment.Changes = await DescribeAsync(before, agreement, was, now, changed, includeMoney: true, cancellationToken);
        amendment.Before = from.ToJsonString();
        amendment.After = to.ToJsonString();
        amendment.UserId = user?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        amendment.UserName = user?.Identity?.Name;
        amendment.CreatedUtc = _clock.UtcNow;

        await _amendments.CreateAsync(amendment, cancellationToken);
        await _notices.AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.Amended, AgreementId = agreement.ItemId, RelatedId = amendment.ItemId }, cancellationToken);
    }

    /// <summary>
    /// Says what an amendment changed. Without money, prices, costs and the recurring lines are left out.
    /// </summary>
    /// <param name="amendment">The amendment.</param>
    /// <param name="includeMoney">Whether the reader may see money.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The changes; without money, none when the amendment doesn't have the terms before and after it.</returns>
    public async Task<IReadOnlyList<string>> DescribeAsync(AgreementAmendment amendment, bool includeMoney, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(amendment);

        // What was said when the amendment was made, in the words of the modules that were on then.
        if (includeMoney)
        {
            return amendment.Changes ?? [];
        }

        if (string.IsNullOrEmpty(amendment.Before) || string.IsNullOrEmpty(amendment.After))
        {
            return [];
        }

        Agreement before, after;

        try
        {
            before = JsonSerializer.Deserialize<Agreement>(amendment.Before, _json);
            after = JsonSerializer.Deserialize<Agreement>(amendment.After, _json);
        }
        catch (JsonException)
        {
            return [];
        }

        var (was, now, changed) = Compare(before, after);

        return await DescribeAsync(before, after, LeaveOutMoney(was), LeaveOutMoney(now), changed, includeMoney: false, cancellationToken);
    }

    private async Task<List<string>> DescribeAsync(Agreement before, Agreement after, JsonObject was, JsonObject now, List<string> changed, bool includeMoney, CancellationToken cancellationToken)
    {
        var texts = new List<string>();
        WriteMoney(was);
        WriteMoney(now);

        foreach (var name in changed)
        {
            texts.AddRange(name == nameof(ExtensibleEntity.Properties)
                ? await DescribePartsAsync(before, after, was[name] as JsonObject, now[name] as JsonObject, includeMoney, cancellationToken)
                : Describe(name, was[name], now[name]));
        }

        return texts;
    }

    // What changed of the parts other modules keep, in their words. What a part holds is never shown: when its module says
    // nothing, or isn't on, the amendment says that other terms changed.
    private async Task<List<string>> DescribePartsAsync(Agreement before, Agreement after, JsonObject was, JsonObject now, bool includeMoney, CancellationToken cancellationToken)
    {
        var texts = new List<string>();
        var other = false;

        foreach (var name in (now ?? []).Select(pair => pair.Key).Union((was ?? []).Select(pair => pair.Key)).Where(name => !JsonNode.DeepEquals(was?[name], now?[name])))
        {
            var told = false;

            foreach (var describer in _describers.Where(describer => string.Equals(describer.PartName, name, StringComparison.Ordinal)))
            {
                try
                {
                    foreach (var change in await describer.DescribeAsync(CopyOf(before), CopyOf(after), cancellationToken) ?? [])
                    {
                        if (!string.IsNullOrWhiteSpace(change?.Text) && (includeMoney || !change.IsMoney))
                        {
                            texts.Add(change.Text.Trim());
                            told = true;
                        }
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _logger.LogError(exception, "The changes of the agreement part {PartName} couldn't be described.", name);
                }
            }

            other |= !told;
        }

        if (other)
        {
            texts.Add(S["Other terms changed."]);
        }

        return texts;
    }

    // Writes the amounts of money of an agreement's terms with their currency, so a change of one says which it is in.
    private static void WriteMoney(JsonObject terms)
    {
        var currency = terms[nameof(Agreement.Currency)] is JsonValue code ? Text(code) : null;

        foreach (var line in ObjectsOf(terms[nameof(Agreement.Additions)]))
        {
            Write(line, nameof(AgreementAddition.UnitPrice));
            Write(line, nameof(AgreementAddition.UnitCost));
        }

        foreach (var milestone in ObjectsOf(terms[nameof(Agreement.Milestones)]))
        {
            Write(milestone, nameof(AgreementMilestone.Amount));
        }

        foreach (var entitlement in ObjectsOf(terms[nameof(Agreement.Entitlements)]))
        {
            var topUp = entitlement[nameof(AgreementEntitlement.TopUp)] as JsonObject;
            Write(entitlement, nameof(AgreementEntitlement.OverageRate));
            Write(topUp, nameof(EntitlementTopUp.Price));

            if (entitlement[nameof(AgreementEntitlement.Kind)] is JsonValue kind && Text(kind) == nameof(EntitlementKind.Money))
            {
                Write(entitlement, nameof(AgreementEntitlement.Amount));
                Write(topUp, nameof(EntitlementTopUp.Amount));
            }
        }

        void Write(JsonObject item, string name)
        {
            if (item?[name] is JsonValue value && value.TryGetValue<decimal>(out var amount))
            {
                item[name] = AgreementCurrencyRules.Format(amount, currency, CultureInfo.InvariantCulture);
            }
        }
    }

    private static IEnumerable<JsonObject> ObjectsOf(JsonNode node)
        => (node as JsonArray ?? []).OfType<JsonObject>();

    private static JsonObject LeaveOutMoney(JsonObject terms)
    {
        terms.Remove(nameof(Agreement.Additions));

        foreach (var milestone in (terms[nameof(Agreement.Milestones)] as JsonArray ?? []).OfType<JsonObject>())
        {
            milestone.Remove(nameof(AgreementMilestone.Amount));
        }

        foreach (var entitlement in (terms[nameof(Agreement.Entitlements)] as JsonArray ?? []).OfType<JsonObject>())
        {
            entitlement.Remove(nameof(AgreementEntitlement.OverageRate));
            (entitlement[nameof(AgreementEntitlement.TopUp)] as JsonObject)?.Remove(nameof(EntitlementTopUp.Price));
        }

        return Filled(terms) as JsonObject ?? new JsonObject();
    }

    // The periods that are over keep the terms they had, though the days that wait for late work aren't over; so does the
    // open period of an entitlement the change ends.
    private async Task<IReadOnlyList<AgreementClosedPeriod>> CloseAsync(Agreement before, Agreement agreement, CancellationToken cancellationToken)
        =>
        [
            .. await _closer.CloseAsync(agreement, before, AgreementPeriods.DayOf(before, _clock.UtcNow).AddDays(-1), cancellationToken),
            .. await _closer.CloseReplacedAsync(agreement, before, cancellationToken),
        ];

    private static bool ChangesOnlyNotes(List<string> changed)
        => changed.TrueForAll(name => _notes.Contains(name, StringComparer.Ordinal));

    // The terms of both without what is empty, and the names of those that differ.
    private static (JsonObject Was, JsonObject Now, List<string> Changed) Compare(Agreement before, Agreement agreement)
    {
        var was = Filled(TermsOf(before)) as JsonObject ?? new JsonObject();
        var now = Filled(TermsOf(agreement)) as JsonObject ?? new JsonObject();

        // The earlier hours only repeated the entitlement written from them: dropping the copy changes nothing.
        if (AgreementEntitlementMapping.IsHoursCopy(before) && (agreement.Hours?.Kind ?? AgreementHoursKind.None) == AgreementHoursKind.None)
        {
            LeaveOutHours(was);
            LeaveOutHours(now);
        }

        return (was, now, [.. now.Select(pair => pair.Key).Union(was.Select(pair => pair.Key)).Where(name => !JsonNode.DeepEquals(was[name], now[name]))]);
    }

    private static void LeaveOutHours(JsonObject terms)
    {
        if (terms[nameof(Agreement.Hours)] is not JsonObject hours)
        {
            return;
        }

        hours.Remove(nameof(AgreementHours.Kind));
        hours.Remove(nameof(AgreementHours.Hours));

        if (hours.Count == 0)
        {
            terms.Remove(nameof(Agreement.Hours));
        }
    }

    // What a node says without what is empty, so a save that writes an empty value where there was none changes nothing. An
    // overage rate of zero is kept: those hours are free, and without a rate they aren't.
    private static JsonNode Filled(JsonNode node)
    {
        switch (node)
        {
            case JsonObject item:
                var kept = new JsonObject();

                foreach (var (name, value) in item)
                {
                    if ((Filled(value) ?? (name == nameof(AgreementEntitlement.OverageRate) ? value?.DeepClone() : null)) is { } filled)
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

        // A group of terms that was added or removed is told by its values, too.
        if ((from is JsonObject || to is JsonObject) && (from ?? new JsonObject()) is JsonObject before && (to ?? new JsonObject()) is JsonObject after)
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

        // Rules and the like have no names to follow them by.
        return HoldsItems(from) || HoldsItems(to) ? [$"{path} changed"] : [$"{path}: {Text(from)} → {Text(to)}"];
    }

    private static bool HoldsItems(JsonNode node)
        => node is JsonObject || node is JsonArray list && list.Any(item => item is not null and not JsonValue);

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

    private sealed class SiteActs : IDisposable
    {
        private AgreementChanges _changes;

        public SiteActs(AgreementChanges changes)
        {
            _changes = changes;
        }

        public void Dispose()
        {
            if (_changes is not null)
            {
                _changes._bySite--;
                _changes = null;
            }
        }
    }
}
