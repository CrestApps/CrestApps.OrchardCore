using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Dispatch.Services;
using CrestApps.OrchardCore.Staff.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Dispatch.AI;

/// <summary>
/// Lists the signed-in technician's own visits from today with their work orders, as the Field page shows them, from
/// <see cref="IFieldSyncService.GetPackAsync"/>. With a visit, it gives that visit in full: its checklists with the
/// question IDs, its lines, notes, sign-offs and what it still needs.
/// </summary>
internal sealed class ListMyVisitsTool : MyVisitToolBase
{
    public const string ToolName = "listMyVisits";

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "visit": { "type": "string", "description": "One of your visits, by its number (V-000012) or its work order's (WO-000012), to get it in full with its checklists. Leave it out to list your visits." }
      },
      "additionalProperties": false
    }
    """);

    public override string Name => ToolName;

    public override string Description => "Lists the signed-in technician's own visits from today, in order, with their work orders, as the Field page shows them. Give a visit to get it in full: its checklist questions with their IDs and answers, its lines, notes, who signed and what it still needs before it can be completed.";

    public override JsonElement JsonSchema => _schema;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, StaffMember worker, CancellationToken cancellationToken)
    {
        var pack = await services.GetRequiredService<IFieldSyncService>().GetPackAsync(worker.ItemId, cancellationToken);

        if (pack is null)
        {
            return NotAWorker;
        }

        var zone = pack.TimeZoneId;
        var reference = DispatchAdminTools.Read(arguments, "visit");

        if (reference is not null)
        {
            var visit = pack.Visits.FirstOrDefault(item =>
                string.Equals(item.Number, reference, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.Id, reference, StringComparison.Ordinal) ||
                string.Equals(item.WorkOrder?.Number, reference, StringComparison.OrdinalIgnoreCase));

            if (visit is null)
            {
                return $"'{reference}' isn't one of your visits from today. Use listMyVisits without a visit to see them.";
            }

            return JsonSerializer.Serialize(new
            {
                timeZone = zone,
                visit = Row(visit, pack, zone),
                workOrder = Detail(visit.WorkOrder),
            }, JsonOptions);
        }

        return JsonSerializer.Serialize(new
        {
            technician = pack.WorkerName,
            timeZone = zone,
            count = pack.Visits.Count,
            visits = pack.Visits.Select(visit => new
            {
                visit = Row(visit, pack, zone),
                workOrder = visit.WorkOrder is null ? null : new
                {
                    number = visit.WorkOrder.Number,
                    summary = visit.WorkOrder.Summary,
                    type = visit.WorkOrder.TypeName,
                    priority = visit.WorkOrder.Priority.ToString(),
                    status = visit.WorkOrder.Status.ToString(),
                    address = visit.WorkOrder.Address,
                    contact = visit.WorkOrder.Contact?.Name,
                },
            }),
            note = pack.Visits.Count == 0 ? "You have no visits from today." : null,
        }, JsonOptions);
    }

    private static object Row(FieldVisit visit, FieldPack pack, string zone)
        => new
        {
            id = visit.Id,
            number = visit.Number,
            status = visit.Status.ToString(),
            start = Local(visit.StartUtc, zone),
            end = Local(visit.EndUtc, zone),
            arrivalWindow = visit.ArrivalStartUtc is null ? null : new { from = Local(visit.ArrivalStartUtc, zone), to = Local(visit.ArrivalEndUtc, zone) },
            lead = visit.IsLead,
            nextStatuses = pack.NextStatuses.GetValueOrDefault(visit.Status.ToString()) ?? [],
        };

    private static object Detail(FieldWorkOrder workOrder)
        => workOrder is null ? null : new
        {
            number = workOrder.Number,
            summary = workOrder.Summary,
            description = workOrder.Description,
            type = workOrder.TypeName,
            priority = workOrder.Priority.ToString(),
            status = workOrder.Status.ToString(),
            address = workOrder.Address,
            accessNotes = workOrder.AccessNotes,
            contact = new { name = workOrder.Contact?.Name, phone = workOrder.Contact?.Phone, email = workOrder.Contact?.Email },
            lines = workOrder.Lines.Select(line => new
            {
                id = line.Id,
                kind = line.Kind.ToString(),
                description = line.Description,
                planned = line.QuantityEstimated,
                used = line.QuantityUsed,
                fromStock = line.IsStocked,
            }),
            checklists = workOrder.Checklists.Select((checklist, index) => new
            {
                index,
                name = checklist.Name,
                questions = checklist.Questions.Select(question => new
                {
                    id = question.Id,
                    text = question.Text,
                    kind = question.Kind.ToString(),
                    required = question.Required,
                    choices = question.Choices is { Count: > 0 } ? question.Choices : null,
                    min = question.Min,
                    max = question.Max,
                    unit = question.Unit,
                    answer = checklist.Answers.FirstOrDefault(answer => answer.QuestionId == question.Id)?.Value,
                }),
            }),
            assets = workOrder.Assets.Select(asset => new { id = asset.Id, number = asset.Number, name = asset.Name, serialNumber = asset.SerialNumber }),
            notes = workOrder.Notes.TakeLast(10).Select(note => new { by = note.By, text = note.Text }),
            signedBy = workOrder.SignedBy,
            requiresSignature = workOrder.RequiresSignature,
            photos = workOrder.Photos,
            requiredPhotos = workOrder.RequiredPhotos,
        };
}
