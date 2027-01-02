using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules.AI;

/// <summary>
/// Reads the decisions about calls and texts that were made or refused, as the page "Outbound decisions" does.
/// </summary>
internal sealed class ListOutboundDecisionsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listOutboundDecisions";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "id": {
          "type": "string",
          "description": "One decision by its id, with every rule that was asked and what was known. The other arguments are ignored."
        },
        "number": {
          "type": "string",
          "description": "Only decisions about this phone number, with + and the country code."
        },
        "outcome": {
          "type": "string",
          "enum": ["Allowed", "NotBefore", "Refused"],
          "description": "Only decisions with this outcome. NotBefore is a contact that was possible only later."
        },
        "page": {
          "type": "integer",
          "minimum": 1,
          "description": "The page to return, from 1."
        },
        "pageSize": {
          "type": "integer",
          "minimum": 1,
          "maximum": 50,
          "description": "Decisions per page, at most 50."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the newest decisions of the calling rules about calls and texts, with the reason of each refusal and whether a person set it aside, or returns one decision with every rule that was asked and what was known then. Use it to explain why somebody wasn't called or texted.";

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
        var decisions = services.GetRequiredService<IOutboundDecisionStore>();

        if (AIModuleTools.ReadString(arguments, "id") is { } id)
        {
            return await decisions.FindByIdAsync(id, cancellationToken) is { } record
                ? AIModuleTools.Json(await DescribeWholeAsync(record, services))
                : $"No decision has the id '{id}'. Call listOutboundDecisions with the phone number to find it.";
        }

        string number = null;

        if (AIModuleTools.ReadString(arguments, "number") is { } numberText)
        {
            number = PhoneNumberNormalization.ToE164OrTrimmed(numberText, services.GetRequiredService<IPhoneNumberService>(), OutboundRulesConstants.DefaultCountry);

            if (!PhoneNumber.IsE164(number))
            {
                return "Nothing was listed: number isn't a phone number. Give it with + and the country code.";
            }
        }

        OutboundOutcome? outcome = null;

        if (AIModuleTools.ReadString(arguments, "outcome") is { } outcomeText)
        {
            if (!Enum.TryParse<OutboundOutcome>(outcomeText, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return $"Nothing was listed: outcome must be one of {string.Join(", ", Enum.GetNames<OutboundOutcome>())}.";
            }

            outcome = parsed;
        }

        var (page, pageSize) = AIModuleTools.ReadPaging(arguments);
        var found = await decisions.PageAsync(new OutboundDecisionQuery
        {
            Destination = number,
            Outcome = outcome,
            Skip = (page - 1) * pageSize,
            Take = pageSize,
        }, cancellationToken);
        var items = new List<object>(found.Decisions.Count);

        foreach (var record in found.Decisions)
        {
            items.Add(await DescribeAsync(record, services));
        }

        return AIModuleTools.Json(new
        {
            items,
            total = found.Count,
            page,
            pageSize,
            truncated = page * pageSize < found.Count,
        });
    }

    private static async Task<object> DescribeAsync(OutboundDecisionRecord record, IServiceProvider services)
    {
        var names = services.GetRequiredService<OutboundRuleNames>();

        return new
        {
            id = record.ItemId,
            number = DescribeNumber(record, names),
            decided = await AIModuleTools.ToLocalAsync(services.GetService<ILocalClock>(), record.DecidedUtc),
            contact = names.DescribeSource(record.Request.SourceKey),
            purpose = names.DescribePurpose(record.Request.Purpose),
            outcome = record.Outcome.ToString(),
            reason = DescribeReason(record, services),
            happened = names.DescribeAttempt(record.AttemptState),
            setAside = record.Overrides.Any(item => item.UsedUtc is not null),
        };
    }

    private static async Task<object> DescribeWholeAsync(OutboundDecisionRecord record, IServiceProvider services)
    {
        var names = services.GetRequiredService<OutboundRuleNames>();
        var describer = services.GetRequiredService<IOutboundDecisionDescriber>();
        var localClock = services.GetService<ILocalClock>();

        return new
        {
            id = record.ItemId,
            number = DescribeNumber(record, names),
            decided = await AIModuleTools.ToLocalAsync(localClock, record.DecidedUtc),
            contact = names.DescribeSource(record.Request.SourceKey),
            purpose = names.DescribePurpose(record.Request.Purpose),
            technology = names.DescribeTechnology(record.Request.Technology),
            outcome = record.Outcome.ToString(),
            reason = DescribeReason(record, services),
            possibleFrom = await AIModuleTools.ToLocalAsync(localClock, record.NotBeforeUtc),
            happened = names.DescribeAttempt(record.AttemptState),
            rules = record.Results.Select(item => new
            {
                kind = names.DescribeFamily(item.Family),
                place = string.IsNullOrEmpty(item.Jurisdiction) ? null : names.DescribePlace(item.Jurisdiction),
                outcome = item.Outcome.ToString(),
                reason = item.Outcome == OutboundOutcome.Allowed ? null : describer.DescribeReason(item.ReasonCode),
                onlyRecorded = !item.Enforced,
            }),
            known = (await services.GetRequiredService<OutboundFactTexts>().DescribeAsync(record.Facts)).Select(fact => new { what = fact.Label, lines = fact.Lines }),
            setAside = record.Overrides.Select(item => new { by = item.UserName, reason = item.Reason, used = item.UsedUtc is not null }),
            missedDuties = record.MissedObligations.Select(kind => names.DescribeObligation(kind)),
        };
    }

    private static string DescribeNumber(OutboundDecisionRecord record, OutboundRuleNames names)
        => record.DestinationHash is null ? names.DescribeNumber(record.Request.Destination) : "Erased number";

    private static string DescribeReason(OutboundDecisionRecord record, IServiceProvider services)
        => record.Outcome == OutboundOutcome.Allowed
            ? null
            : services.GetRequiredService<IOutboundDecisionDescriber>().DescribeReason(record.ReasonCode);
}
