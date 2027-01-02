using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.DncRegistry;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// The platform's own rules and data with facts a test sets, for tests that judge a contact without a site.
/// </summary>
internal static class OutboundRulesKit
{
    // Numbers of the ranges kept for fiction: 555-0100 to 555-0199.
    public static readonly PhoneNumber Destination = PhoneNumber.FromE164("+13055550101");
    public static readonly PhoneNumber OwnNumber = PhoneNumber.FromE164("+12125550199");

    public static OutboundRuleSet RuleSet { get; } = new EmbeddedOutboundRuleSetProvider().GetRuleSet();

    public static OutboundRuleEvaluator Evaluator { get; } = CreateEvaluator();

    public static OutboundContactRequest Selling(OutboundTechnology technology = OutboundTechnology.HumanDialed, string channel = ConsentChannels.Phone)
        => new()
        {
            SourceKey = "test",
            AttemptKey = "attempt-1",
            Channel = channel,
            Purpose = ConsentPurposes.Marketing,
            Technology = technology,
            Destination = Destination,
            CallerId = OwnNumber,
        };

    /// <summary>
    /// Returns facts of a contact nothing speaks against but what the test adds.
    /// </summary>
    public static List<OutboundFact> Facts(params string[] places)
        =>
        [
            Site(),
            At([.. places.Select(place => (place, Array.Empty<string>()))]),
            OutboundFact.Known(OutboundFactKeys.OptOut, new OptOutFact()),
            OutboundFact.Known(OutboundFactKeys.DoNotCall, new DoNotCallFact { Lists = [NotListed("US"), NotListed("CA")] }),
            OutboundFact.Known(OutboundFactKeys.ConsentGrants, new ConsentGrantsFact()),
            OutboundFact.Known(OutboundFactKeys.Attempts, new AttemptsFact()),
            OutboundFact.Known(OutboundFactKeys.CallerId, new CallerIdFact { IsGiven = true, HasNumberList = true, Ownership = CallerIdOwnership.Owned, CanBeCalledBack = true }),
            OutboundFact.Unknown(OutboundFactKeys.SenderRegistration),
            OutboundFact.Unknown(OutboundFactKeys.ReassignedNumber),
            OutboundFact.Unknown(OutboundFactKeys.OwnHours),
        ];

    /// <summary>
    /// Returns the places a person can be in, with the time zones the evidence names.
    /// </summary>
    public static OutboundFact At(params (string Jurisdiction, string[] TimeZoneIds)[] places)
        => OutboundFact.Known(OutboundFactKeys.Location, new LocationFact
        {
            NumberCountry = "US",
            Places = [.. places.Select(place => new PlaceEvidence
            {
                Jurisdiction = place.Jurisdiction,
                TimeZoneIds = place.TimeZoneIds,
                Evidence = PlaceEvidenceKinds.Number,
            })],
        });

    /// <summary>
    /// Returns the facts of a site whose lawyer reviewed every rule.
    /// </summary>
    public static OutboundFact Site(Action<SiteRulesFact> change = null)
    {
        var due = new DateOnly(2099, 12, 31);
        var site = new SiteRulesFact
        {
            Confirmations =
            [
                .. RuleSet.Definitions.Select(definition => new RuleConfirmation { RuleId = definition.Id, RuleHash = definition.Hash, ReviewDue = due }),
                .. RuleSet.Jurisdictions.Select(place => new RuleConfirmation { RuleId = OutboundReviewStates.GetId(place), RuleHash = place.Hash, ReviewDue = due }),
            ],
        };

        change?.Invoke(site);

        return OutboundFact.Known(OutboundFactKeys.SiteRules, site);
    }

    public static OutboundFact Agreed(params ConsentGrantFact[] grants)
        => OutboundFact.Known(OutboundFactKeys.ConsentGrants, new ConsentGrantsFact { Grants = grants });

    public static List<OutboundFact> With(this List<OutboundFact> facts, OutboundFact fact)
    {
        facts.RemoveAll(known => known.Key == fact.Key);
        facts.Add(fact);

        return facts;
    }

    public static OutboundDecision Evaluate(OutboundContactRequest request, IEnumerable<OutboundFact> facts, DateTime nowUtc)
        => Evaluator.Evaluate(RuleSet, request, new OutboundFacts(facts), nowUtc);

    /// <summary>
    /// Returns the moment a clock in a place shows a time.
    /// </summary>
    public static DateTime Local(string timeZoneId, string time)
        => TimeZoneInfo.ConvertTimeToUtc(DateTime.Parse(time, System.Globalization.CultureInfo.InvariantCulture), TimeZoneInfo.FindSystemTimeZoneById(timeZoneId));

    private static DoNotCallListAnswer NotListed(string country)
        => new() { Name = country, Country = country, State = DoNotCallListState.NotListed };

    private static OutboundRuleEvaluator CreateEvaluator()
    {
        var services = new ServiceCollection();
        services.AddOutboundRules();

        return new OutboundRuleEvaluator(services
            .Where(service => service.ServiceType == typeof(IOutboundRule))
            .Select(service => (IOutboundRule)Activator.CreateInstance(service.ImplementationType)));
    }

    /// <summary>
    /// Creates the service that names sources, families and places, without translations.
    /// </summary>
    public static OutboundRuleNames CreateNames()
    {
        var factory = new Mock<IStringLocalizerFactory>();
        factory.Setup(item => item.Create(It.IsAny<Type>())).Returns(new PassThroughStringLocalizer<OutboundRuleNames>());
        factory.Setup(item => item.Create(It.IsAny<string>(), It.IsAny<string>())).Returns(new PassThroughStringLocalizer<OutboundRuleNames>());

        return new OutboundRuleNames(
            new EmbeddedOutboundRuleSetProvider(),
            new ConsentPurposeNames(new PassThroughStringLocalizer<ConsentPurposeNames>()),
            new DefaultPhoneNumberService(),
            factory.Object,
            Options.Create(new OutboundSourceOptions()),
            new PassThroughStringLocalizer<OutboundRuleNames>());
    }
}
