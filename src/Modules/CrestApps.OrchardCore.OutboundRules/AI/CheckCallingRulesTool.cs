using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.OutboundRules.ViewModels;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules.AI;

/// <summary>
/// Says whether a number can be called or texted at this moment, why not, and when it can first, as the page "Check a
/// number" does. Nobody is contacted and no decision is kept.
/// </summary>
internal sealed class CheckCallingRulesTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "checkCallingRules";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "number": {
          "type": "string",
          "description": "The phone number, with + and the country code. Without them it is read as a number of the United States or Canada."
        },
        "way": {
          "type": "string",
          "enum": ["CallByPerson", "CallByDialer", "CallByAI", "TextByPerson", "AutomatedText"],
          "description": "How the person is contacted. CallByPerson when not given."
        },
        "purpose": {
          "type": "string",
          "enum": ["Marketing", "Informational", "Transactional"],
          "description": "Why the person is contacted. Marketing, the strictest, when not given."
        },
        "callerId": {
          "type": "string",
          "description": "The number the person sees, when it is known."
        }
      },
      "required": ["number"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Says whether the calling rules allow a call or text to a phone number at this moment, which rules are against it, and when it is first possible. It contacts nobody. It reports the rules this site is set up with and is not legal advice.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var phoneNumbers = services.GetRequiredService<IPhoneNumberService>();

        if (!TryReadNumber(AIModuleTools.ReadString(arguments, "number"), phoneNumbers, out var number))
        {
            return "Nothing was checked: give the whole phone number in number, with + and the country code.";
        }

        var callerIdText = AIModuleTools.ReadString(arguments, "callerId");

        if (!TryReadNumber(callerIdText, phoneNumbers, out var callerId) && callerIdText is not null)
        {
            return "Nothing was checked: callerId isn't a phone number. Leave it out when it isn't known.";
        }

        var wayText = AIModuleTools.ReadString(arguments, "way") ?? nameof(OutboundContactWay.CallByPerson);

        if (!Enum.TryParse<OutboundContactWay>(wayText, ignoreCase: true, out var way) || !Enum.IsDefined(way))
        {
            return $"Nothing was checked: way must be one of {string.Join(", ", Enum.GetNames<OutboundContactWay>())}.";
        }

        var purposeText = AIModuleTools.ReadString(arguments, "purpose") ?? ConsentPurposes.Marketing;
        var purpose = OutboundPurposes.Choosable.FirstOrDefault(item => string.Equals(item, purposeText, StringComparison.OrdinalIgnoreCase));

        if (purpose is null)
        {
            return $"Nothing was checked: purpose must be one of {string.Join(", ", OutboundPurposes.Choosable)}.";
        }

        var result = await services.GetRequiredService<OutboundNumberCheck>().CheckAsync(way.CreateCheck(number, callerId, purpose), cancellationToken);
        var decision = result.Decision;
        var describer = services.GetRequiredService<IOutboundDecisionDescriber>();
        var names = services.GetRequiredService<OutboundRuleNames>();

        return AIModuleTools.Json(new
        {
            number = names.DescribeNumber(number),
            way = way.ToString(),
            purpose,
            outcome = decision.Outcome.ToString(),
            reason = decision.IsAllowed ? null : describer.DescribeReason(decision.ReasonCode),
            firstPossible = decision.IsAllowed
                ? null
                : await AIModuleTools.ToLocalAsync(services.GetService<ILocalClock>(), result.FirstAllowedUtc),
            against = decision.Results
                .Where(item => item.Outcome != OutboundOutcome.Allowed)
                .Select(item => new
                {
                    kind = names.DescribeFamily(item.Family),
                    place = string.IsNullOrEmpty(item.Jurisdiction) ? null : names.DescribePlace(item.Jurisdiction),
                    reason = describer.DescribeReason(item.ReasonCode),
                    onlyRecorded = !item.Enforced,
                })
                .Distinct(),
            duties = decision.Obligations.Select(item => names.DescribeObligation(item.Kind, item.Value)).Distinct(),
        });
    }

    private static bool TryReadNumber(string text, IPhoneNumberService phoneNumbers, out PhoneNumber number)
    {
        number = default;

        return text is not null &&
            PhoneNumber.TryFromE164(PhoneNumberNormalization.ToE164OrTrimmed(text, phoneNumbers, OutboundRulesConstants.DefaultCountry), out number);
    }
}
