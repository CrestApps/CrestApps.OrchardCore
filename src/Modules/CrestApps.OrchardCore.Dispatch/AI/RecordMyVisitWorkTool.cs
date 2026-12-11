using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Dispatch.Services;
using CrestApps.OrchardCore.Staff.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using YesSql;

namespace CrestApps.OrchardCore.Dispatch.AI;

/// <summary>
/// Records the signed-in technician's work on one of their own visits, as the Field page does, through
/// <see cref="IFieldSyncService.ApplyAsync"/>: checklist answers, a note, the parts used from the work order's lines, the
/// customer's typed sign-off and a follow-up. Each change is applied in order and reported on its own, so one refused
/// answer does not undo the others. Photos and drawn signatures are taken on the Field page.
/// </summary>
internal sealed class RecordMyVisitWorkTool : MyVisitToolBase
{
    public const string ToolName = "recordMyVisitWork";

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "visit": { "type": "string", "description": "One of your visits, by its number (V-000012) or its work order's (WO-000012), from listMyVisits." },
        "answers": {
          "type": "array",
          "description": "Checklist answers, from the checklists listMyVisits gives for the visit.",
          "items": {
            "type": "object",
            "properties": {
              "checklist": { "type": "integer", "minimum": 0, "description": "The checklist's index." },
              "questionId": { "type": "string", "description": "The question's ID." },
              "value": { "type": "string", "description": "The answer, fitting the question's kind: Yes or No, Pass, Fail or NA, a number, text, or one of its choices (several choices joined with commas)." }
            },
            "required": ["checklist", "questionId", "value"],
            "additionalProperties": false
          }
        },
        "note": { "type": "string", "description": "A note for the work order's history." },
        "partsUsed": {
          "type": "array",
          "description": "Parts or time used from the work order's lines.",
          "items": {
            "type": "object",
            "properties": {
              "lineId": { "type": "string", "description": "The line's ID, from listMyVisits." },
              "quantity": { "type": "number", "exclusiveMinimum": 0 },
              "locationId": { "type": "string", "description": "For a stocked part, where it came from, such as your van; leave it out for the default." }
            },
            "required": ["lineId", "quantity"],
            "additionalProperties": false
          }
        },
        "signedBy": { "type": "string", "description": "The name the customer gave when they signed off the work. Only when the customer said so." },
        "followUp": { "type": "string", "description": "What a follow-up work order is for, such as \"Fit the part that was ordered\"; it is made for the same customer, place and assets." }
      },
      "required": ["visit"],
      "additionalProperties": false
    }
    """);

    public override string Name => ToolName;

    public override string Description => "Records the signed-in technician's work on one of their own visits: checklist answers, a note, the parts used from the work order's lines, the customer's sign-off by the name they gave, and a follow-up work order. Each change is reported on its own. Photos and drawn signatures are taken on the Field page.";

    public override JsonElement JsonSchema => _schema;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, StaffMember worker, CancellationToken cancellationToken)
    {
        var (visit, refused) = await FindMyVisitAsync(services, worker, DispatchAdminTools.Read(arguments, "visit"), cancellationToken);

        if (visit is null)
        {
            return refused;
        }

        var commands = new List<(string What, FieldCommand Command)>();

        if (ReadArray(arguments, "answers") is { } answers)
        {
            foreach (var answer in answers)
            {
                if (answer.ValueKind != JsonValueKind.Object || Int(answer, "checklist") is not { } index || Text(answer, "questionId") is not { } questionId)
                {
                    return "Nothing was recorded: each answer needs a checklist index, a questionId and a value.";
                }

                var command = Command(services, FieldCommandKind.Answer, visit);

                command.ChecklistIndex = index;
                command.QuestionId = questionId;
                command.Value = Text(answer, "value");
                commands.Add(($"answer to {questionId}", command));
            }
        }

        if (DispatchAdminTools.Read(arguments, "note") is { } note)
        {
            var command = Command(services, FieldCommandKind.Note, visit);

            command.Text = note;
            commands.Add(("note", command));
        }

        if (ReadArray(arguments, "partsUsed") is { } parts)
        {
            foreach (var part in parts)
            {
                if (part.ValueKind != JsonValueKind.Object || Text(part, "lineId") is not { } lineId || Decimal(part, "quantity") is not { } quantity || quantity <= 0)
                {
                    return "Nothing was recorded: each part used needs a lineId and a quantity above 0.";
                }

                var command = Command(services, FieldCommandKind.Part, visit);

                command.LineId = lineId;
                command.Quantity = quantity;
                command.LocationId = Text(part, "locationId");
                commands.Add(($"part used on line {lineId}", command));
            }
        }

        if (DispatchAdminTools.Read(arguments, "signedBy") is { } signedBy)
        {
            // A typed name with no drawing is a signature, as on the Field page.
            var command = Command(services, FieldCommandKind.Signature, visit);

            command.Name = signedBy;
            commands.Add(("sign-off", command));
        }

        if (DispatchAdminTools.Read(arguments, "followUp") is { } followUp)
        {
            var command = Command(services, FieldCommandKind.FollowUp, visit);

            command.Text = followUp;
            commands.Add(("follow-up", command));
        }

        if (commands.Count == 0)
        {
            return "Nothing was recorded: give answers, a note, partsUsed, signedBy or followUp.";
        }

        var results = await services.GetRequiredService<IFieldSyncService>().ApplyAsync(worker.ItemId, [.. commands.Select(item => item.Command)], user.Identity?.Name ?? worker.DisplayName, cancellationToken);

        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

        var outcomes = commands.Zip(results, (item, result) => new
        {
            change = item.What,
            recorded = result.Outcome != FieldCommandOutcome.Rejected,
            reason = result.Outcome == FieldCommandOutcome.Rejected ? result.Reason : null,
        }).ToList();

        return JsonSerializer.Serialize(new
        {
            visit = visit.Number,
            recorded = outcomes.Count(outcome => outcome.recorded),
            refused = outcomes.Count(outcome => !outcome.recorded),
            changes = outcomes,
        }, JsonOptions);
    }

    private static List<JsonElement> ReadArray(AIFunctionArguments arguments, string name)
    {
        if (!DispatchAdminTools.Has(arguments, name))
        {
            return null;
        }

        var value = arguments[name] is JsonElement element ? element : JsonSerializer.SerializeToElement(arguments[name]);

        return value.ValueKind == JsonValueKind.Array ? [.. value.EnumerateArray()] : [];
    }

    private static string Text(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static int? Int(JsonElement item, string name)
        => int.TryParse(Text(item, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static decimal? Decimal(JsonElement item, string name)
        => decimal.TryParse(Text(item, name), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
}
