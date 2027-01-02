using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Rules;

/// <summary>
/// Everything a rule may look at.
/// </summary>
public sealed class OutboundRuleContext
{
    private static readonly TimeSpan _defaultRetryDelay = TimeSpan.FromMinutes(10);

    private readonly IReadOnlyList<RulePlace> _places;
    private readonly Dictionary<string, IReadOnlyList<ApplicableRule>> _applicable = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundRuleContext"/> class.
    /// </summary>
    /// <param name="request">The contact, with its channel, purpose and technology filled in.</param>
    /// <param name="facts">The facts.</param>
    /// <param name="ruleSet">The rules in force.</param>
    /// <param name="nowUtc">The time the contact is judged for.</param>
    /// <param name="retryDelay">How long to wait when a fact couldn't be read; ten minutes by default.</param>
    public OutboundRuleContext(
        OutboundContactRequest request,
        OutboundFacts facts,
        OutboundRuleSet ruleSet,
        DateTime nowUtc,
        TimeSpan? retryDelay = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(ruleSet);

        Request = request;
        Facts = facts;
        RuleSet = ruleSet;
        NowUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        RetryUtc = NowUtc + (retryDelay ?? _defaultRetryDelay);
        Site = facts.Get(OutboundFactKeys.SiteRules).As<SiteRulesFact>() ?? new SiteRulesFact();
        Location = facts.Get(OutboundFactKeys.Location).As<LocationFact>();
        _places = GetPlaces();
    }

    /// <summary>
    /// Gets the contact, with its channel, purpose and technology filled in.
    /// </summary>
    public OutboundContactRequest Request { get; }

    /// <summary>
    /// Gets the facts.
    /// </summary>
    public OutboundFacts Facts { get; }

    /// <summary>
    /// Gets the rules in force.
    /// </summary>
    public OutboundRuleSet RuleSet { get; }

    /// <summary>
    /// Gets the time the contact is judged for.
    /// </summary>
    public DateTime NowUtc { get; }

    /// <summary>
    /// Gets when to ask again when a fact couldn't be read.
    /// </summary>
    public DateTime RetryUtc { get; }

    /// <summary>
    /// Gets whether the platform chose the number or the moment, or something other than a person speaks. An unknown
    /// technology counts as automated.
    /// </summary>
    public bool IsAutomated => Request.Technology.IsAutomated();

    /// <summary>
    /// Gets whether the contact is marketing.
    /// </summary>
    public bool IsMarketing => string.Equals(Request.Purpose, ConsentPurposes.Marketing, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets what the site added to the law.
    /// </summary>
    public SiteRulesFact Site { get; }

    /// <summary>
    /// Gets where the person can be, or <see langword="null"/> when it isn't known.
    /// </summary>
    public LocationFact Location { get; }

    /// <summary>
    /// Gets the places the person can be in, each in each of its time zones. Without any evidence it is the whole
    /// country of the number.
    /// </summary>
    public IReadOnlyList<RulePlace> Places => _places;

    /// <summary>
    /// Returns the rule data of a family that applies to the contact: of every place the person can be in and of its
    /// country, in the version of that place's day.
    /// </summary>
    /// <param name="family">The family, one of <see cref="OutboundRuleFamilies"/>.</param>
    public IReadOnlyList<ApplicableRule> GetRules(string family)
    {
        ArgumentNullException.ThrowIfNull(family);

        if (_applicable.TryGetValue(family, out var rules))
        {
            return rules;
        }

        rules = FindRules(family);
        _applicable[family] = rules;

        return rules;
    }

    /// <summary>
    /// Returns the rule data of every family that applies to the contact.
    /// </summary>
    public IReadOnlyList<ApplicableRule> GetAllRules()
        => GetRules(string.Empty);

    /// <summary>
    /// Returns the day it is at a place.
    /// </summary>
    /// <param name="timeZoneId">The place's time zone, as an IANA name.</param>
    public DateOnly GetDay(string timeZoneId)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(NowUtc, TimeZoneInfo.FindSystemTimeZoneById(timeZoneId)));

    private List<ApplicableRule> FindRules(string family)
    {
        var found = new Dictionary<(OutboundRuleDefinition, OutboundRuleVersion), List<RulePlace>>();

        foreach (var place in _places)
        {
            AddRules(place, place.Jurisdiction);

            var country = OutboundRuleSet.GetCountry(place.Jurisdiction);

            if (!string.Equals(country, place.Jurisdiction, StringComparison.OrdinalIgnoreCase))
            {
                AddRules(place, country);
            }
        }

        return found
            .Select(pair => new ApplicableRule(pair.Key.Item1, pair.Key.Item2, pair.Value))
            .ToList();

        void AddRules(RulePlace place, string jurisdiction)
        {
            foreach (var definition in RuleSet.GetDefinitions(jurisdiction))
            {
                if ((family.Length > 0 && !string.Equals(definition.Family, family, StringComparison.Ordinal)) ||
                    !definition.AppliesTo.Includes(Request.Channel, Request.Purpose, Request.Technology))
                {
                    continue;
                }

                var version = definition.GetVersion(GetDay(place.TimeZoneId));

                if (version is null)
                {
                    continue;
                }

                if (!found.TryGetValue((definition, version), out var places))
                {
                    places = [];
                    found.Add((definition, version), places);
                }

                places.Add(place);
            }
        }
    }

    private List<RulePlace> GetPlaces()
    {
        var places = new List<RulePlace>();

        foreach (var evidence in Location?.Places ?? [])
        {
            Add(evidence.Jurisdiction, evidence.TimeZoneIds);
        }

        if (places.Count == 0 && !string.IsNullOrEmpty(Location?.NumberCountry))
        {
            Add(Location.NumberCountry, []);
        }

        return places;

        void Add(string jurisdiction, string[] timeZoneIds)
        {
            if (string.IsNullOrEmpty(jurisdiction))
            {
                return;
            }

            if (timeZoneIds.Length == 0)
            {
                timeZoneIds = RuleSet.GetJurisdiction(jurisdiction)?.TimeZoneIds ??
                    RuleSet.GetJurisdiction(OutboundRuleSet.GetCountry(jurisdiction))?.TimeZoneIds ??
                    [];
            }

            foreach (var timeZoneId in timeZoneIds)
            {
                var place = new RulePlace(jurisdiction, timeZoneId);

                if (!places.Contains(place))
                {
                    places.Add(place);
                }
            }
        }
    }
}
