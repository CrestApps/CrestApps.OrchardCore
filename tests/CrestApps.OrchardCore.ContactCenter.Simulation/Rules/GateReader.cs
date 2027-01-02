using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.DncRegistry;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Reference;
using CrestApps.OrchardCore.OutboundRules.Rules;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Asks the real rules of the gate about a contact: the same classes and the same data as on a site, with every rule
/// confirmed by somebody, and without a database.
/// </summary>
internal sealed class GateReader
{
    // Numbers of the ranges kept for fiction.
    private static readonly PhoneNumber _person = PhoneNumber.FromE164("+13055550101");
    private static readonly PhoneNumber _company = PhoneNumber.FromE164("+12125550199");

    private readonly OutboundRuleEvaluator _evaluator = CreateEvaluator();
    private readonly OutboundRuleSet _rules;
    private readonly OutboundReplayer _replayer;
    private readonly Lazy<OutboundRuleSet> _storedRules;
    private readonly RuleConfirmation[] _confirmations;

    /// <summary>
    /// Initializes a new instance of the <see cref="GateReader"/> class.
    /// </summary>
    /// <param name="rules">The rules. The product's own when nothing is given.</param>
    public GateReader(OutboundRuleSet rules = null)
    {
        _rules = rules ?? ProductRules;
        _replayer = new OutboundReplayer(_evaluator, Options.Create(new OutboundRulesOptions()));
        _storedRules = new Lazy<OutboundRuleSet>(() => OutboundRuleSetReader.ReadWritten(_rules.Version, OutboundRuleSetReader.Write(_rules)));

        var due = new DateOnly(2099, 12, 31);

        _confirmations =
        [
            .. _rules.Definitions.Select(rule => new RuleConfirmation { RuleId = rule.Id, RuleHash = rule.Hash, ReviewDue = due }),
            .. _rules.Jurisdictions.Select(place => new RuleConfirmation { RuleId = OutboundReviewStates.GetId(place), RuleHash = place.Hash, ReviewDue = due }),
        ];
    }

    /// <summary>
    /// Gets the rules that come with the product.
    /// </summary>
    public static OutboundRuleSet ProductRules { get; } = new EmbeddedOutboundRuleSetProvider().GetRuleSet();

    /// <summary>
    /// Asks the gate.
    /// </summary>
    /// <param name="contact">The contact.</param>
    /// <param name="settings">What the company asks for itself.</param>
    /// <returns>The decision.</returns>
    public OutboundDecision Read(PlannedContact contact, OwnSettings settings)
        => _evaluator.Evaluate(_rules, CreateRequest(contact), new OutboundFacts(CreateFacts(contact, settings)), contact.AtUtc);

    /// <summary>
    /// Stores a decision, reads it back and makes it again with the rules of that time.
    /// </summary>
    /// <param name="contact">The contact.</param>
    /// <param name="settings">What the company asks for on top of the law.</param>
    /// <returns>Whether every rule says the same.</returns>
    public bool IsRepeatable(PlannedContact contact, OwnSettings settings)
    {
        var facts = new OutboundFacts(CreateFacts(contact, settings));
        var record = new OutboundDecisionRecord { ItemId = "decision", Request = CreateRequest(contact) };
        record.Apply(_evaluator.Evaluate(_rules, record.Request, facts, contact.AtUtc), facts.All);

        var stored = JObject.FromObject(record).ToJsonString();

        return _replayer.Replay(JObject.Parse(stored).ToObject<OutboundDecisionRecord>(), _storedRules.Value)?.IsSame == true;
    }

    private static OutboundContactRequest CreateRequest(PlannedContact contact)
        => new()
        {
            SourceKey = "simulation",
            AttemptKey = "simulation",
            Channel = GetChannel(contact.IsText),
            Purpose = GetPurpose(contact.Reason),
            Technology = GetTechnology(contact),
            Destination = _person,
            CallerId = _company,
            Topic = contact.Subject,
            CallbackRequest = contact.AskedToCallBackUtc is { } askedUtc
                ? new OutboundCallbackRequest { Number = _person, RequestedUtc = askedUtc, RecordId = "callback" }
                : null,
        };

    private IEnumerable<OutboundFact> CreateFacts(PlannedContact contact, OwnSettings settings)
    {
        var site = new SiteRulesFact { Confirmations = _confirmations };
        settings.Apply(site);

        var country = contact.Places[0].Code[..2];

        yield return OutboundFact.Known(OutboundFactKeys.SiteRules, site);

        yield return OutboundFact.Known(OutboundFactKeys.Location, new LocationFact
        {
            NumberCountry = country,
            Places = [.. contact.Places.Select((place, index) => new PlaceEvidence
            {
                Jurisdiction = place.Code,
                TimeZoneIds = place.TimeZoneId is null ? [] : [place.TimeZoneId],
                Evidence = index == 0 ? PlaceEvidenceKinds.Number : PlaceEvidenceKinds.ContactAddress,
            })],
        });

        yield return OutboundFact.Known(OutboundFactKeys.OptOut, new OptOutFact
        {
            Stops =
            [
                .. contact.SaidStopToCalls ? [new OptOutEntry { Channel = ConsentChannels.Phone, Source = "call" }] : Array.Empty<OptOutEntry>(),
                .. contact.SaidStopToTexts ? [new OptOutEntry { Channel = ConsentChannels.Sms, Source = "text" }] : Array.Empty<OptOutEntry>(),
            ],
        });

        yield return OutboundFact.Known(OutboundFactKeys.DoNotCall, new DoNotCallFact
        {
            Lists = contact.Registry == RegistryKnowledge.NeverAsked
                ? []
                :
                [
                    new DoNotCallListAnswer
                    {
                        Name = country,
                        Country = country,
                        AsOfUtc = contact.AtUtc.AddDays(-contact.RegistryAgeDays),
                        State = contact.Registry switch
                        {
                            RegistryKnowledge.There => DoNotCallListState.Listed,
                            RegistryKnowledge.DidNotAnswer => DoNotCallListState.CouldNotCheck,
                            _ => DoNotCallListState.NotListed,
                        },
                    },
                ],
        });

        yield return OutboundFact.Known(OutboundFactKeys.ConsentGrants, new ConsentGrantsFact
        {
            Grants = [.. contact.Agreements.Select(CreateGrant)],
        });

        yield return OutboundFact.Known(OutboundFactKeys.Attempts, new AttemptsFact
        {
            Attempts = [.. contact.Earlier.Select(earlier => new AttemptFact
            {
                AtUtc = earlier.AtUtc,
                Channel = GetChannel(earlier.IsText),
                Purpose = ConsentPurposes.Marketing,
                Topic = earlier.Subject,
            })],
        });

        yield return OutboundFact.Known(OutboundFactKeys.ReassignedNumber, new ReassignedNumberFact
        {
            Answer = contact.HasNewOwner ? ReassignedNumberAnswer.Yes : ReassignedNumberAnswer.No,
            AskedUtc = contact.AtUtc,
        });

        // What a law says about the number that is shown and about texts of a company isn't about the person; other tests
        // check it.
        yield return OutboundFact.Known(OutboundFactKeys.CallerId, new CallerIdFact
        {
            IsGiven = true,
            HasNumberList = true,
            Ownership = CallerIdOwnership.Owned,
            CanBeCalledBack = true,
        });

        yield return OutboundFact.Known(OutboundFactKeys.SenderRegistration, new SenderRegistrationFact
        {
            State = SenderRegistrationState.Registered,
        });

        yield return OutboundFact.Unknown(OutboundFactKeys.OwnHours);
    }

    private static ConsentGrantFact CreateGrant(Agreement agreement, int index)
        => new()
        {
            GrantId = $"agreement-{index}",
            Kind = agreement.Strength switch
            {
                AgreementStrength.Signed => ConsentGrantKind.ExpressWritten,
                AgreementStrength.Said => ConsentGrantKind.Express,
                _ => ConsentGrantKind.Implied,
            },
            Basis = agreement.Deal,
            Channel = GetChannel(agreement.ForTexts),
            Purposes = [GetPurpose(agreement.For)],
            Technologies =
            [
                .. agreement.NamesMadeVoice ? [nameof(OutboundTechnology.ArtificialVoice), nameof(OutboundTechnology.PrerecordedVoice)] : Array.Empty<string>(),
                .. agreement.NamesAutodialer ? [nameof(OutboundTechnology.AutomatedDialing)] : Array.Empty<string>(),
            ],
            GivenUtc = agreement.GivenUtc,
            RevokedUtc = agreement.TakenBackUtc,
        };

    private static string GetChannel(bool isText)
        => isText ? ConsentChannels.Sms : ConsentChannels.Phone;

    private static string GetPurpose(ContactReason reason)
        => reason switch
        {
            ContactReason.Selling => ConsentPurposes.Marketing,
            ContactReason.Telling => ConsentPurposes.Informational,
            ContactReason.AboutADeal => ConsentPurposes.Transactional,
            ContactReason.AskedToCallBack => ConsentPurposes.RequestedCallback,
            ContactReason.Answering => ConsentPurposes.ConversationReply,
            _ => ConsentPurposes.SecurityCode,
        };

    private static OutboundTechnology GetTechnology(PlannedContact contact)
    {
        var technology = OutboundTechnology.None;

        if (contact.Way.HasFlag(ContactWay.ByHand))
        {
            technology |= OutboundTechnology.HumanDialed;
        }

        if (contact.Way.HasFlag(ContactWay.FromAList))
        {
            technology |= contact.IsText ? OutboundTechnology.BulkMessage : OutboundTechnology.AutomatedDialing;
        }

        if (contact.Way.HasFlag(ContactWay.WithAMadeVoice))
        {
            // A machine that writes a text is no voice, but it is a machine.
            technology |= contact.IsText
                ? OutboundTechnology.AIConversation
                : OutboundTechnology.ArtificialVoice | OutboundTechnology.AIConversation;
        }

        return technology;
    }

    private static OutboundRuleEvaluator CreateEvaluator()
    {
        var services = new ServiceCollection();
        services.AddOutboundRules();

        return new OutboundRuleEvaluator(services
            .Where(service => service.ServiceType == typeof(IOutboundRule))
            .Select(service => (IOutboundRule)Activator.CreateInstance(service.ImplementationType)));
    }
}
