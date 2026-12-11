using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Dispatch.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using CrestApps.OrchardCore.WorkOrders.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using static CrestApps.OrchardCore.WorkOrders.AI.WorkOrderToolSupport;

namespace CrestApps.OrchardCore.WorkOrders.AI;

/// <summary>
/// Creates a work order from a conversation, such as a customer's call. It needs
/// <see cref="WorkOrdersPermissions.ManageWorkOrders"/> and works without Dispatch.
/// </summary>
internal sealed class WorkOrderCreateTool : WorkOrderToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "workOrderCreate";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "typeName": { "type": "string", "description": "The work order type, such as Furnace repair. Leave out to use the only type, or to be told the types." },
            "summary": { "type": "string", "description": "What is wrong or wanted, in a few words." },
            "description": { "type": "string", "description": "The details the customer gave." },
            "priority": { "type": "string", "enum": ["Low", "Normal", "High", "Urgent"] },
            "contactName": { "type": "string" },
            "contactPhone": { "type": "string" },
            "contactEmail": { "type": "string" },
            "street": { "type": "string", "description": "The service address's street and number." },
            "city": { "type": "string" },
            "region": { "type": "string", "description": "The state or region." },
            "postalCode": { "type": "string" },
            "accessNotes": { "type": "string", "description": "How to get in, such as a gate code." }
          },
          "required": ["summary"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Creates a work order with the customer's problem, contact and service address, and gives its number. Confirm the details with the person first.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override Permission Permission => WorkOrdersPermissions.ManageWorkOrders;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var types = (await services.GetRequiredService<WorkOrderSettingManager<WorkOrderType>>().GetAllAsync(cancellationToken)).ToList();
        var typeName = Read(arguments, "typeName");
        var type = typeName is null
            ? types.Count == 1 ? types[0] : null
            : types.FirstOrDefault(item => string.Equals(item.Name, typeName, StringComparison.OrdinalIgnoreCase));

        if (type is null)
        {
            return WorkOrderToolSupport.Json(new { error = "Choose the type of work order.", types = types.Select(item => item.Name) });
        }

        var service = services.GetRequiredService<WorkOrderService>();
        var workOrder = await service.NewAsync(type.ItemId, cancellationToken);

        workOrder.Summary = Read(arguments, "summary");
        workOrder.Description = Read(arguments, "description");
        workOrder.AccessNotes = Read(arguments, "accessNotes");

        if (Enum.TryParse<WorkOrderPriority>(Read(arguments, "priority"), true, out var priority))
        {
            workOrder.Priority = priority;
        }

        workOrder.Contact = new WorkOrderContact { Name = Read(arguments, "contactName"), Phone = Read(arguments, "contactPhone"), Email = Read(arguments, "contactEmail") };

        if (Read(arguments, "street") is { } street)
        {
            workOrder.ServiceAddress = new Address { AddressLine1 = street, City = Read(arguments, "city"), Region = Read(arguments, "region"), PostalCode = Read(arguments, "postalCode") };
        }

        var result = await service.CreateAsync(workOrder, user.Identity?.Name, cancellationToken);

        if (result.Errors.Count > 0)
        {
            return WorkOrderToolSupport.Json(new { error = string.Join(" ", result.Errors) });
        }

        if (await SaveAsync(services, cancellationToken) is { } saveError)
        {
            return saveError;
        }

        return WorkOrderToolSupport.Json(new { number = result.WorkOrder.Number, type = type.Name, status = result.WorkOrder.Status.ToString() });
    }
}

/// <summary>
/// Gives where a work order stands: its status, due times and, when Dispatch is on, its visits. It needs
/// <see cref="WorkOrdersPermissions.ViewWorkOrders"/>.
/// </summary>
internal sealed class WorkOrderStatusTool : WorkOrderToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "workOrderStatus";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "number": { "type": "string", "description": "The work order's number, such as WO-000012." }
          },
          "required": ["number"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Gives a work order's status, when it must be answered and resolved by, and its visits with their technicians, times and ETA.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override Permission Permission => WorkOrdersPermissions.ViewWorkOrders;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindWorkOrderAsync(services, Read(arguments, "number"), cancellationToken) is not { } workOrder)
        {
            return $"No work order is numbered '{Read(arguments, "number")}'.";
        }

        var visits = new List<object>();

        foreach (var visit in await WorkOrderVisits.ListAsync(services, workOrder, cancellationToken))
        {
            visits.Add(new
            {
                number = visit.Number,
                status = visit.Status.ToString(),
                start = await LocalAsync(services, visit.StartUtc),
                end = await LocalAsync(services, visit.EndUtc),
                technicians = await WorkOrderVisits.TechniciansAsync(services, visit, cancellationToken),
                eta = await LocalAsync(services, visit.EtaUtc),
                atRisk = visit.AtRiskReason,
            });
        }

        return WorkOrderToolSupport.Json(new
        {
            number = workOrder.Number,
            summary = workOrder.Summary,
            status = workOrder.Status.ToString(),
            priority = workOrder.Priority.ToString(),
            respondBy = await LocalAsync(services, workOrder.Sla?.RespondByUtc),
            resolveBy = await LocalAsync(services, workOrder.Sla?.ResolveByUtc),
            visits = WorkOrderVisits.IsOn(services) ? visits : null,
            timeZone = await GetTimeZoneIdAsync(services),
        });
    }
}

/// <summary>
/// Gives what a technician needs to know about a work order before going: the job, the history and what is left. It
/// needs <see cref="WorkOrdersPermissions.ViewWorkOrders"/>.
/// </summary>
internal sealed class WorkOrderSummarizeTool : WorkOrderToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "workOrderSummarize";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "number": { "type": "string", "description": "The work order's number, such as WO-000012." }
          },
          "required": ["number"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Gives a work order's details and history (notes, checklist answers, parts used, signatures and visits), so they can be summarized for a technician.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override Permission Permission => WorkOrdersPermissions.ViewWorkOrders;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindWorkOrderAsync(services, Read(arguments, "number"), cancellationToken) is not { } workOrder)
        {
            return $"No work order is numbered '{Read(arguments, "number")}'.";
        }

        var notes = new List<object>();

        foreach (var note in await services.GetRequiredService<WorkOrderService>().GetNotesAsync(workOrder.ItemId, 20, cancellationToken))
        {
            notes.Add(new { at = await LocalAsync(services, note.Utc), by = note.By, text = note.Text });
        }

        var visits = new List<object>();

        foreach (var visit in await WorkOrderVisits.ListAsync(services, workOrder, cancellationToken))
        {
            visits.Add(new { number = visit.Number, status = visit.Status.ToString(), start = await LocalAsync(services, visit.StartUtc), incompleteReason = visit.IncompleteReason });
        }

        return WorkOrderToolSupport.Json(new
        {
            number = workOrder.Number,
            summary = workOrder.Summary,
            description = workOrder.Description,
            status = workOrder.Status.ToString(),
            accessNotes = workOrder.AccessNotes,
            contact = workOrder.Contact?.Name,
            notes,
            checklists = workOrder.Checklists.Select(checklist => new
            {
                name = checklist.Name,
                answers = checklist.Questions.Select(question => new { question = question.Text, answer = checklist.Answers.FirstOrDefault(answer => answer.QuestionId == question.Id)?.Value }),
            }),
            parts = workOrder.Lines.Where(line => line.QuantityUsed > 0).Select(line => new { line.Description, used = line.QuantityUsed }),
            signedBy = workOrder.Signatures.Select(signature => signature.Name),
            photos = workOrder.Attachments.Count,
            visits = WorkOrderVisits.IsOn(services) ? visits : null,
        });
    }
}

/// <summary>
/// A work order's visits, read through Dispatch's service when the Dispatch feature is on; without it a work order has no
/// visits to show.
/// </summary>
internal static class WorkOrderVisits
{
    /// <summary>
    /// Returns whether Dispatch is on, so visits can be read.
    /// </summary>
    public static bool IsOn(IServiceProvider services)
        => services.GetService<IDispatchService>() is not null;

    /// <summary>
    /// Lists the work order's visits, or none without Dispatch.
    /// </summary>
    public static async Task<IReadOnlyList<ServiceVisit>> ListAsync(IServiceProvider services, WorkOrder workOrder, CancellationToken cancellationToken)
        => services.GetService<IDispatchService>() is { } dispatch
            ? await dispatch.ListForWorkOrderAsync(workOrder.ItemId, cancellationToken)
            : [];

    /// <summary>
    /// Names the technicians of a visit, from the staff directory.
    /// </summary>
    public static async Task<string> TechniciansAsync(IServiceProvider services, ServiceVisit visit, CancellationToken cancellationToken)
    {
        var ids = visit.WorkerIds ?? [];
        var names = ids.Count == 0 || services.GetService<IStaffDirectory>() is not { } directory
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : await directory.GetNamesAsync(ids, cancellationToken);

        return string.Join(", ", ids.Select(id => names.TryGetValue(id, out var name) && !string.IsNullOrEmpty(name) ? name : id));
    }
}
