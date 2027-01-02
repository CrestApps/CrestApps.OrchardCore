using CrestApps.OrchardCore.Skills.Models;
using System.Globalization;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using CrestApps.OrchardCore.WorkOrders.Core.Indexes;
using CrestApps.OrchardCore.WorkOrders.Models;
using CrestApps.OrchardCore.WorkOrders.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Media;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.WorkOrders.Core.Services;

/// <summary>
/// The result of a change to a work order.
/// </summary>
public sealed class WorkOrderResult
{
    /// <summary>
    /// Gets the work order.
    /// </summary>
    public WorkOrder WorkOrder { get; init; }

    /// <summary>
    /// Gets why it was refused; empty when it succeeded.
    /// </summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether it succeeded.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;

    internal static WorkOrderResult Fail(params string[] errors) => new() { Errors = errors };
}

/// <summary>
/// Creates, changes, completes, bills and follows up work orders, keeping their service level timers.
/// </summary>
public sealed class WorkOrderService
{
    // More than any job uses, and far under what a total could overflow with.
    private const decimal MaxQuantity = 1_000_000;

    // A date far outside these years can't be moved between time zones, or shown.
    private const int FirstYear = 1900;
    private const int LastYear = 2999;

    private readonly ISession _session;
    private readonly INumberSequence _numberSequence;
    private readonly WorkOrderStore _store;
    private readonly WorkOrderSettingManager<WorkOrderType> _types;
    private readonly WorkOrderSettingManager<ChecklistTemplate> _checklists;
    private readonly WorkOrderSettingManager<WorkOrderSubStatus> _subStatuses;
    private readonly WorkOrderServiceLevels _serviceLevels;
    private readonly ITimelineService _timeline;
    private readonly IEnumerable<IWorkOrderHandler> _handlers;
    private readonly IEnumerable<IWorkOrderObserver> _observers;
    private readonly IEnumerable<IWorkOrderPartsService> _parts;
    private readonly WorkOrderBiller _biller;
    private readonly IServiceProvider _services;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkOrderService"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="numberSequence">The locked sequence that work order numbers come from.</param>
    /// <param name="store">The work order store.</param>
    /// <param name="types">The work order types.</param>
    /// <param name="checklists">The checklist templates.</param>
    /// <param name="subStatuses">The sub-statuses.</param>
    /// <param name="serviceLevels">The work order's service level timers.</param>
    /// <param name="timeline">The timeline its notes and history are kept on.</param>
    /// <param name="handlers">The work order handlers.</param>
    /// <param name="observers">The work order observers.</param>
    /// <param name="parts">The parts service, when Inventory is on.</param>
    /// <param name="biller">Bills completed work orders, when Transactions or Invoicing is on.</param>
    /// <param name="services">The services, for the agreements when they are on.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public WorkOrderService(
        ISession session,
        INumberSequence numberSequence,
        WorkOrderStore store,
        WorkOrderSettingManager<WorkOrderType> types,
        WorkOrderSettingManager<ChecklistTemplate> checklists,
        WorkOrderSettingManager<WorkOrderSubStatus> subStatuses,
        WorkOrderServiceLevels serviceLevels,
        ITimelineService timeline,
        IEnumerable<IWorkOrderHandler> handlers,
        IEnumerable<IWorkOrderObserver> observers,
        IEnumerable<IWorkOrderPartsService> parts,
        WorkOrderBiller biller,
        IServiceProvider services,
        IClock clock,
        IStringLocalizer<WorkOrderService> stringLocalizer)
    {
        _session = session;
        _numberSequence = numberSequence;
        _store = store;
        _types = types;
        _checklists = checklists;
        _subStatuses = subStatuses;
        _serviceLevels = serviceLevels;
        _timeline = timeline;
        _handlers = handlers;
        _observers = observers;
        _parts = parts;
        _biller = biller;
        _services = services;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets a value indicating whether parts used come off Inventory.
    /// </summary>
    public bool TracksParts => _parts.Any();

    /// <summary>
    /// Gets a value indicating whether completed work orders are invoiced.
    /// </summary>
    public bool Bills => _biller.Bills;

    /// <summary>
    /// Makes a new work order with its type's defaults: priority, duration, skills, lines, checklists and policy.
    /// </summary>
    /// <param name="typeId">The type.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The work order, not saved, or <see langword="null"/> when the type doesn't exist.</returns>
    public async Task<WorkOrder> NewAsync(string typeId, CancellationToken cancellationToken = default)
    {
        var type = string.IsNullOrEmpty(typeId) ? null : await _types.FindByIdAsync(typeId, cancellationToken);

        if (type is null)
        {
            return null;
        }

        var workOrder = new WorkOrder
        {
            ItemId = CrestApps.Core.UniqueId.GenerateId(),
            TypeId = type.ItemId,
            Priority = type.DefaultPriority,
            EstimatedMinutes = type.DefaultDurationMinutes,
            RequiredSkills = [.. type.RequiredSkills.Select(skill => new SkillRequirement { SkillId = skill.SkillId, MinProficiency = skill.MinProficiency })],
            Lines = [.. type.DefaultLines.Select(line => Copy(line))],
            Sla = new WorkOrderSla { PolicyId = type.ServiceLevelPolicyId },
        };

        foreach (var templateId in type.ChecklistTemplateIds)
        {
            if (await _checklists.FindByIdAsync(templateId, cancellationToken) is { } template)
            {
                workOrder.Checklists.Add(new WorkOrderChecklist { TemplateId = template.ItemId, Name = template.Name, Questions = [.. template.Questions] });
            }
        }

        return workOrder;
    }

    /// <summary>
    /// Saves a new work order: its number, its service level due times and its first note.
    /// </summary>
    /// <param name="workOrder">The work order, from <see cref="NewAsync"/>.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result.</returns>
    public async Task<WorkOrderResult> CreateAsync(WorkOrder workOrder, string actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workOrder);

        var errors = await ValidateAsync(workOrder, cancellationToken);

        if (errors.Count > 0)
        {
            return new WorkOrderResult { WorkOrder = workOrder, Errors = errors };
        }

        var now = _clock.UtcNow;

        workOrder.ItemId ??= CrestApps.Core.UniqueId.GenerateId();
        workOrder.Status = WorkOrderStatus.New;
        workOrder.CreatedUtc = now;
        workOrder.Number ??= await NextNumberAsync(cancellationToken);

        foreach (var line in workOrder.Lines)
        {
            line.Id ??= CrestApps.Core.UniqueId.GenerateId();
        }

        await _serviceLevels.StartAsync(workOrder, now, cancellationToken);

        foreach (var handler in _handlers)
        {
            await handler.CreatingAsync(workOrder, cancellationToken);
        }

        await NoteAsync(workOrder, actor, S["Created."]);
        await _store.CreateAsync(workOrder, cancellationToken);
        await NotifyAsync(workOrder, WorkOrdersConstants.Events.Created, null, cancellationToken);

        return new WorkOrderResult { WorkOrder = workOrder };
    }

    /// <summary>
    /// Saves the details of a work order: what, where, who for, its lines' plans.
    /// </summary>
    /// <param name="workOrder">The work order, loaded and changed.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result.</returns>
    public async Task<WorkOrderResult> UpdateAsync(WorkOrder workOrder, string actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workOrder);

        var errors = await ValidateAsync(workOrder, cancellationToken);

        if (errors.Count > 0)
        {
            return new WorkOrderResult { WorkOrder = workOrder, Errors = errors };
        }

        foreach (var handler in _handlers)
        {
            await handler.UpdatingAsync(workOrder, cancellationToken);
        }

        await _serviceLevels.UpdatedAsync(workOrder, cancellationToken);
        await NoteAsync(workOrder, actor, S["Details changed."]);
        await _store.UpdateAsync(workOrder, cancellationToken);

        return new WorkOrderResult { WorkOrder = workOrder };
    }

    /// <summary>
    /// Moves a work order to another status, keeping the service level clock: the first move out of New is the
    /// response, and the clock stops while it waits.
    /// </summary>
    /// <param name="id">The work order.</param>
    /// <param name="status">The new status; Completed only through <see cref="CompleteAsync"/>.</param>
    /// <param name="subStatusId">The sub-status, or <see langword="null"/>.</param>
    /// <param name="note">Why, or <see langword="null"/>.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result.</returns>
    public async Task<WorkOrderResult> ChangeStatusAsync(string id, WorkOrderStatus status, string subStatusId, string note, string actor, CancellationToken cancellationToken = default)
    {
        var workOrder = await _store.FindByIdAsync(id, cancellationToken);

        if (workOrder is null)
        {
            return WorkOrderResult.Fail(S["The work order doesn't exist."]);
        }

        if (status == WorkOrderStatus.Completed)
        {
            return WorkOrderResult.Fail(S["Complete a work order with 'Complete', which checks it is finished."]);
        }

        if (status == WorkOrderStatus.Canceled && string.IsNullOrWhiteSpace(note))
        {
            return WorkOrderResult.Fail(S["Say why the work order is canceled."]);
        }

        var subStatus = string.IsNullOrEmpty(subStatusId) ? null : await _subStatuses.FindByIdAsync(subStatusId, cancellationToken);

        if (subStatus is not null && subStatus.ParentStatus != status)
        {
            return WorkOrderResult.Fail(S["{0} belongs to {1}, not {2}.", subStatus.Name, subStatus.ParentStatus.Text(), status.Text()]);
        }

        if (status == workOrder.Status && subStatus?.ItemId == workOrder.SubStatusId)
        {
            return new WorkOrderResult { WorkOrder = workOrder };
        }

        if (status != workOrder.Status && !WorkOrderStatusRules.CanMove(workOrder.Status, status))
        {
            return WorkOrderResult.Fail(S["A work order can't move from {0} to {1}.", workOrder.Status.Text(), status.Text()]);
        }

        var previous = workOrder.Status;

        await MoveAsync(workOrder, status, subStatus, cancellationToken);

        if (status == WorkOrderStatus.Canceled)
        {
            workOrder.CancelReason = note.Trim();
        }

        if (status == WorkOrderStatus.Closed)
        {
            workOrder.ClosedUtc = _clock.UtcNow;
            workOrder.ClosedBy = actor;
        }

        await NoteAsync(workOrder, actor, string.IsNullOrWhiteSpace(note) ? S["{0} to {1}.", previous.Text(), Label(status, subStatus)] : S["{0} to {1}: {2}", previous.Text(), Label(status, subStatus), note.Trim()]);
        await _store.UpdateAsync(workOrder, cancellationToken);
        await NotifyAsync(workOrder, WorkOrdersConstants.Events.StatusChanged, new Dictionary<string, object> { ["PreviousStatus"] = previous.ToString() }, cancellationToken);

        return new WorkOrderResult { WorkOrder = workOrder };
    }

    /// <summary>
    /// Records parts used from a product line, taking them off the stock location when Inventory is on.
    /// </summary>
    /// <param name="id">The work order.</param>
    /// <param name="lineId">The line.</param>
    /// <param name="quantity">How many.</param>
    /// <param name="locationId">The stock location, such as the van's.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result.</returns>
    public async Task<WorkOrderResult> UsePartAsync(string id, string lineId, decimal quantity, string locationId, string actor, CancellationToken cancellationToken = default)
    {
        var workOrder = await _store.FindByIdAsync(id, cancellationToken);
        var line = workOrder?.Lines.FirstOrDefault(item => item.Id == lineId);

        if (line is null)
        {
            return WorkOrderResult.Fail(S["The line doesn't exist."]);
        }

        if (quantity <= 0)
        {
            return WorkOrderResult.Fail(S["Enter how many were used."]);
        }

        if (quantity > MaxQuantity)
        {
            return WorkOrderResult.Fail(S["Enter {0} or fewer.", MaxQuantity.ToString("N0", CultureInfo.CurrentCulture)]);
        }

        if (!WorkOrderStatusRules.IsOpen(workOrder.Status))
        {
            return WorkOrderResult.Fail(S["Parts can't be added to a {0} work order.", workOrder.Status.Text().ToLowerInvariant()]);
        }

        if (line.Kind == WorkOrderLineKind.Product && !string.IsNullOrEmpty(line.StockItemId))
        {
            if (string.IsNullOrEmpty(locationId))
            {
                return WorkOrderResult.Fail(S["Choose where the parts came from."]);
            }

            line.LocationId = locationId;

            foreach (var parts in _parts)
            {
                if (await parts.UseAsync(workOrder, line, quantity, actor, cancellationToken) is { } refused)
                {
                    return WorkOrderResult.Fail(refused);
                }
            }
        }

        line.QuantityUsed += quantity;
        await NoteAsync(workOrder, actor, S["Used {0} × {1}.", quantity.ToString("0.##", CultureInfo.CurrentCulture), line.Description]);
        await _store.UpdateAsync(workOrder, cancellationToken);

        return new WorkOrderResult { WorkOrder = workOrder };
    }

    /// <summary>
    /// Answers a checklist question, checking the answer fits it.
    /// </summary>
    /// <param name="id">The work order.</param>
    /// <param name="checklistIndex">The checklist, by position.</param>
    /// <param name="questionId">The question.</param>
    /// <param name="value">The answer.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result.</returns>
    public Task<WorkOrderResult> AnswerAsync(string id, int checklistIndex, string questionId, string value, string actor, CancellationToken cancellationToken = default)
        => AnswerAsync(id, checklistIndex, questionId, value, actor, null, cancellationToken);

    /// <summary>
    /// Answers a checklist question at the time it was given, such as on a device offline, checking the answer fits it.
    /// </summary>
    /// <param name="id">The work order.</param>
    /// <param name="checklistIndex">The checklist, by position.</param>
    /// <param name="questionId">The question.</param>
    /// <param name="value">The answer.</param>
    /// <param name="actor">Who.</param>
    /// <param name="answeredUtc">When it was answered, never later than now; <see langword="null"/> for now.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result.</returns>
    public async Task<WorkOrderResult> AnswerAsync(string id, int checklistIndex, string questionId, string value, string actor, DateTime? answeredUtc, CancellationToken cancellationToken = default)
    {
        var workOrder = await _store.FindByIdAsync(id, cancellationToken);
        var checklist = workOrder is not null && checklistIndex >= 0 && checklistIndex < workOrder.Checklists.Count ? workOrder.Checklists[checklistIndex] : null;
        var question = checklist?.Questions.FirstOrDefault(item => item.Id == questionId);

        if (question is null)
        {
            return WorkOrderResult.Fail(S["The question doesn't exist."]);
        }

        // What was completed, and perhaps signed for, stays as it was.
        if (!WorkOrderStatusRules.IsOpen(workOrder.Status))
        {
            return WorkOrderResult.Fail(S["Answers can't be changed on a {0} work order.", workOrder.Status.Text().ToLowerInvariant()]);
        }

        value = string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        if (value is not null && Check(question, value) is { } refused)
        {
            return WorkOrderResult.Fail(refused);
        }

        checklist.Answers.RemoveAll(answer => answer.QuestionId == questionId);

        if (value is not null)
        {
            var now = _clock.UtcNow;

            checklist.Answers.Add(new ChecklistAnswer { QuestionId = questionId, Value = value, Utc = answeredUtc is { } at && at < now ? at : now, By = actor });
        }

        await _store.UpdateAsync(workOrder, cancellationToken);

        return new WorkOrderResult { WorkOrder = workOrder };
    }

    /// <summary>
    /// Records the customer's signature.
    /// </summary>
    /// <param name="id">The work order.</param>
    /// <param name="name">Who signed.</param>
    /// <param name="imagePath">The signature image in the media library, or <see langword="null"/>.</param>
    /// <param name="actor">Who took it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result.</returns>
    public Task<WorkOrderResult> SignAsync(string id, string name, string imagePath, string actor, CancellationToken cancellationToken = default)
        => SignAsync(id, name, imagePath, stored: false, actor, cancellationToken);

    /// <summary>
    /// Records the customer's signature with an image the caller has just saved itself, such as the technician app's,
    /// which may be kept outside the media library.
    /// </summary>
    /// <param name="id">The work order.</param>
    /// <param name="name">Who signed.</param>
    /// <param name="imagePath">Where the image was saved.</param>
    /// <param name="actor">Who took it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result.</returns>
    public Task<WorkOrderResult> SignStoredFileAsync(string id, string name, string imagePath, string actor, CancellationToken cancellationToken = default)
        => SignAsync(id, name, imagePath, stored: true, actor, cancellationToken);

    private async Task<WorkOrderResult> SignAsync(string id, string name, string imagePath, bool stored, string actor, CancellationToken cancellationToken)
    {
        var workOrder = await _store.FindByIdAsync(id, cancellationToken);

        if (workOrder is null)
        {
            return WorkOrderResult.Fail(S["The work order doesn't exist."]);
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return WorkOrderResult.Fail(S["Enter the name of who signed."]);
        }

        if (!WorkOrderStatusRules.IsOpen(workOrder.Status))
        {
            return WorkOrderResult.Fail(S["A {0} work order can't be signed.", workOrder.Status.Text().ToLowerInvariant()]);
        }

        imagePath = string.IsNullOrWhiteSpace(imagePath) ? null : imagePath.Trim();

        if (imagePath is not null && !stored && !await WorkOrderFiles.ExistsAsync(_services.GetService<IMediaFileStore>(), imagePath))
        {
            return WorkOrderResult.Fail(S["The signature image isn't in the media library."]);
        }

        workOrder.Signatures.Add(new WorkOrderSignature { Name = name.Trim(), ImagePath = imagePath, Utc = _clock.UtcNow });
        await NoteAsync(workOrder, actor, S["Signed by {0}.", name.Trim()]);
        await _store.UpdateAsync(workOrder, cancellationToken);

        return new WorkOrderResult { WorkOrder = workOrder };
    }

    /// <summary>
    /// Adds a photo or document, such as one taken on the job.
    /// </summary>
    /// <param name="id">The work order.</param>
    /// <param name="path">The file in the media library.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result.</returns>
    public Task<WorkOrderResult> AttachAsync(string id, string path, string actor, CancellationToken cancellationToken = default)
        => AttachAsync(id, path, stored: false, actor, cancellationToken);

    /// <summary>
    /// Adds a file the caller has just saved itself, such as the technician app's photo, which may be kept outside the
    /// media library.
    /// </summary>
    /// <param name="id">The work order.</param>
    /// <param name="path">Where the file was saved.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result.</returns>
    public Task<WorkOrderResult> AttachStoredFileAsync(string id, string path, string actor, CancellationToken cancellationToken = default)
        => AttachAsync(id, path, stored: true, actor, cancellationToken);

    private async Task<WorkOrderResult> AttachAsync(string id, string path, bool stored, string actor, CancellationToken cancellationToken)
    {
        var workOrder = await _store.FindByIdAsync(id, cancellationToken);

        if (workOrder is null)
        {
            return WorkOrderResult.Fail(S["The work order doesn't exist."]);
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            return WorkOrderResult.Fail(S["Choose the file."]);
        }

        if (!WorkOrderStatusRules.IsOpen(workOrder.Status))
        {
            return WorkOrderResult.Fail(S["Files can't be added to a {0} work order.", workOrder.Status.Text().ToLowerInvariant()]);
        }

        if (!workOrder.Attachments.Contains(path.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            if (!stored && !await WorkOrderFiles.ExistsAsync(_services.GetService<IMediaFileStore>(), path.Trim()))
            {
                return WorkOrderResult.Fail(S["The file isn't in the media library."]);
            }

            workOrder.Attachments.Add(path.Trim());
            await NoteAsync(workOrder, actor, S["Added {0}.", Path.GetFileName(path.Trim())]);
            await _store.UpdateAsync(workOrder, cancellationToken);
        }

        return new WorkOrderResult { WorkOrder = workOrder };
    }

    /// <summary>
    /// Adds a note.
    /// </summary>
    /// <param name="id">The work order.</param>
    /// <param name="text">The note.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result.</returns>
    public async Task<WorkOrderResult> AddNoteAsync(string id, string text, string actor, CancellationToken cancellationToken = default)
    {
        var workOrder = await _store.FindByIdAsync(id, cancellationToken);

        if (workOrder is null || string.IsNullOrWhiteSpace(text))
        {
            return WorkOrderResult.Fail(S["Write the note."]);
        }

        var errors = await NoteAsync(workOrder, actor, text.Trim(), TimelineConstants.Kinds.Note);

        if (errors.Count > 0)
        {
            return WorkOrderResult.Fail([.. errors]);
        }

        await _store.UpdateAsync(workOrder, cancellationToken);

        return new WorkOrderResult { WorkOrder = workOrder };
    }

    /// <summary>
    /// Completes a work order once its required answers, signature and photos are in, and invoices it when it is
    /// billable and Transactions is on.
    /// </summary>
    /// <param name="id">The work order.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result.</returns>
    public async Task<WorkOrderResult> CompleteAsync(string id, string actor, CancellationToken cancellationToken = default)
    {
        var workOrder = await _store.FindByIdAsync(id, cancellationToken);

        if (workOrder is null)
        {
            return WorkOrderResult.Fail(S["The work order doesn't exist."]);
        }

        if (!WorkOrderStatusRules.CanMove(workOrder.Status, WorkOrderStatus.Completed))
        {
            return WorkOrderResult.Fail(S["Only a work order in progress can be completed."]);
        }

        var type = await _types.FindByIdAsync(workOrder.TypeId, cancellationToken);
        var missing = new List<string>();

        foreach (var checklist in workOrder.Checklists)
        {
            var hidden = GetHiddenQuestions(checklist);

            foreach (var question in checklist.Questions.Where(question => question.Required && !hidden.Contains(question.Id ?? string.Empty)))
            {
                if (!checklist.Answers.Any(answer => answer.QuestionId == question.Id))
                {
                    missing.Add(S["Answer \"{0}\" on {1}.", question.Text, checklist.Name]);
                }
            }
        }

        if (type?.RequiresSignature == true && workOrder.Signatures.Count == 0)
        {
            missing.Add(S["The customer must sign."]);
        }

        if (type?.RequiredPhotos > 0 && workOrder.Attachments.Count < type.RequiredPhotos)
        {
            missing.Add(S["Add at least {0} photos.", type.RequiredPhotos]);
        }

        if (missing.Count > 0)
        {
            return new WorkOrderResult { WorkOrder = workOrder, Errors = missing };
        }

        await MoveAsync(workOrder, WorkOrderStatus.Completed, null, cancellationToken);
        workOrder.CompletedUtc = _clock.UtcNow;

        var amount = type is not null && (type.BillingMode != WorkOrderBillingMode.NotBillable || workOrder.AgreedPrice is not null) && string.IsNullOrEmpty(workOrder.InvoiceTransactionId)
            ? WorkOrderBillingRules.BillableAmount(workOrder, type)
            : 0;

        if (amount > 0)
        {
            await SetAgreedCurrencyAsync(workOrder, cancellationToken);
        }

        await NoteAsync(workOrder, actor, S["Completed."]);
        await _store.UpdateAsync(workOrder, cancellationToken);

        if (amount > 0 && _biller.Bills)
        {
            var (billed, failed) = await _biller.BillAsync(workOrder, type, amount, cancellationToken);

            // Billing saved the completion first, which detached what was loaded.
            workOrder = await _store.FindByIdAsync(workOrder.ItemId, cancellationToken);
            workOrder.InvoiceTransactionId = billed?.TransactionId;
            workOrder.InvoiceId = billed?.InvoiceId;

            if (failed)
            {
                await NoteAsync(workOrder, actor, S["It couldn't be invoiced."]);
            }

            await _store.UpdateAsync(workOrder, cancellationToken);
        }

        await NotifyAsync(workOrder, WorkOrdersConstants.Events.Completed, null, cancellationToken);

        return new WorkOrderResult { WorkOrder = workOrder };
    }

    /// <summary>
    /// Gets the newest notes and history of a work order, oldest first, as the field app and the AI tools read them.
    /// </summary>
    /// <param name="workOrderId">The work order.</param>
    /// <param name="take">How many entries, at most.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The notes.</returns>
    public async Task<IReadOnlyList<WorkOrderNote>> GetNotesAsync(string workOrderId, int take = 50, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(workOrderId))
        {
            return [];
        }

        var page = await _timeline.ListAsync(new TimelineQuery
        {
            Subject = new RecordRef(WorkOrdersConstants.RecordKind, workOrderId),
            IncludeInternal = true,
            Take = take,
        }, cancellationToken);

        return [.. page.Entries
            .Where(entry => !string.IsNullOrEmpty(entry.Body))
            .Reverse()
            .Select(entry => new WorkOrderNote { Utc = entry.CreatedUtc, By = entry.AuthorName, Text = entry.Body })];
    }

    /// <summary>
    /// Makes a follow-up work order for the same customer, place and assets.
    /// </summary>
    /// <param name="id">The work order.</param>
    /// <param name="summary">What the follow-up is for.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result, with the follow-up.</returns>
    public async Task<WorkOrderResult> FollowUpAsync(string id, string summary, string actor, CancellationToken cancellationToken = default)
    {
        var parent = await _store.FindByIdAsync(id, cancellationToken);

        if (parent is null)
        {
            return WorkOrderResult.Fail(S["The work order doesn't exist."]);
        }

        var followUp = await NewAsync(parent.TypeId, cancellationToken);

        if (followUp is null)
        {
            return WorkOrderResult.Fail(S["The work order's type doesn't exist anymore."]);
        }

        followUp.Summary = string.IsNullOrWhiteSpace(summary) ? S["Follow-up to {0}", parent.Number] : summary.Trim();
        followUp.Description = parent.Description;
        followUp.CustomerId = parent.CustomerId;
        followUp.AccountId = parent.AccountId;
        followUp.ContactId = parent.ContactId;
        followUp.Contact = parent.Contact;
        followUp.ServiceAddress = parent.ServiceAddress;
        followUp.AccessNotes = parent.AccessNotes;
        followUp.AssetIds = [.. parent.AssetIds];
        followUp.ParentWorkOrderId = parent.ItemId;
        followUp.Source = parent.Source;
        followUp.SourceId = parent.SourceId;

        return await CreateAsync(followUp, actor, cancellationToken);
    }

    /// <summary>
    /// Gives a work order by its id.
    /// </summary>
    /// <param name="id">The work order.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The work order, or <see langword="null"/>.</returns>
    public ValueTask<WorkOrder> FindAsync(string id, CancellationToken cancellationToken = default) => _store.FindByIdAsync(id, cancellationToken);

    // A visit made before work orders kept the currency of their agreed price takes the agreement's when it is billed.
    private async Task SetAgreedCurrencyAsync(WorkOrder workOrder, CancellationToken cancellationToken)
    {
        if (workOrder.AgreedPrice is null || !string.IsNullOrWhiteSpace(workOrder.AgreedCurrency) || string.IsNullOrEmpty(workOrder.AgreementId))
        {
            return;
        }

        // Asked for only here: the agreements are another feature's, which may be off.
        if (_services.GetService<IAgreementManager>() is { } agreements && await agreements.FindByIdAsync(workOrder.AgreementId, cancellationToken) is { } agreement)
        {
            workOrder.AgreedCurrency = agreement.Currency;
        }
    }

    /// <summary>
    /// Tells whether a question shows, given the answers so far. Pure.
    /// </summary>
    /// <param name="checklist">The checklist.</param>
    /// <param name="question">The question.</param>
    /// <returns><see langword="true"/> when it shows.</returns>
    public static bool IsShown(WorkOrderChecklist checklist, ChecklistQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);

        return !GetHiddenQuestions(checklist).Contains(question.Id ?? string.Empty);
    }

    /// <summary>
    /// Gets the questions of a checklist that don't show, given the answers so far: a question shows when its rule is
    /// met, and a question that depends on a hidden one is hidden too. Pure.
    /// </summary>
    /// <param name="checklist">The checklist.</param>
    /// <returns>The ids of the hidden questions.</returns>
    public static IReadOnlySet<string> GetHiddenQuestions(WorkOrderChecklist checklist)
    {
        ArgumentNullException.ThrowIfNull(checklist);

        var rules = new Dictionary<string, ConditionRule>(StringComparer.Ordinal);
        var kinds = new Dictionary<string, ChecklistQuestionKind>(StringComparer.Ordinal);

        foreach (var item in checklist.Questions.Where(item => !string.IsNullOrEmpty(item.Id)))
        {
            kinds[item.Id] = item.Kind;

            if (item.GetRule() is { } rule)
            {
                rules[item.Id] = rule;
            }
        }

        return ConditionalVisibility.GetHidden(rules, source =>
        {
            if (!kinds.TryGetValue(source, out var kind))
            {
                return null;
            }

            var answer = checklist.Answers.FirstOrDefault(item => item.QuestionId == source)?.Value;

            if (answer is null)
            {
                return ConditionValue.Empty;
            }

            // A multiple-choice answer keeps its choices one per line.
            return kind == ChecklistQuestionKind.MultiChoice
                ? new ConditionValue(answer.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                : ConditionValue.Of(answer);
        });
    }

    private string Check(ChecklistQuestion question, string value)
    {
        switch (question.Kind)
        {
            case ChecklistQuestionKind.YesNo when value is not ("Yes" or "No"):
                return S["Answer \"{0}\" with 'Yes' or 'No'.", question.Text];
            case ChecklistQuestionKind.PassFailNA when value is not ("Pass" or "Fail" or "N/A"):
                return S["Answer \"{0}\" with 'Pass', 'Fail' or 'N/A'.", question.Text];
            case ChecklistQuestionKind.Number or ChecklistQuestionKind.MeterReading:
                if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
                {
                    return S["Answer \"{0}\" with a number.", question.Text];
                }

                if (number < question.Min || number > question.Max)
                {
                    return S["\"{0}\" must be from {1} to {2}.", question.Text, question.Min?.ToString(CultureInfo.CurrentCulture) ?? "…", question.Max?.ToString(CultureInfo.CurrentCulture) ?? "…"];
                }

                break;
            case ChecklistQuestionKind.Choice when !question.Choices.Contains(value, StringComparer.OrdinalIgnoreCase):
                return S["Choose an answer to \"{0}\" from its list.", question.Text];
            case ChecklistQuestionKind.MultiChoice when value.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(item => !question.Choices.Contains(item, StringComparer.OrdinalIgnoreCase)):
                return S["Choose answers to \"{0}\" from its list.", question.Text];
            case ChecklistQuestionKind.Date when !DateOnly.TryParse(value, CultureInfo.InvariantCulture, out _):
                return S["Answer \"{0}\" with a date.", question.Text];
        }

        return null;
    }

    private async Task MoveAsync(WorkOrder workOrder, WorkOrderStatus status, WorkOrderSubStatus subStatus, CancellationToken cancellationToken)
    {
        workOrder.Status = status;
        workOrder.SubStatusId = subStatus?.ItemId;

        // The first move to a response status answers it, a status that waits stops the timers, and a finished or
        // canceled work order ends them.
        await _serviceLevels.MovedAsync(workOrder, subStatus, _clock.UtcNow, cancellationToken);
    }

    private async Task<IReadOnlyList<string>> ValidateAsync(WorkOrder workOrder, CancellationToken cancellationToken)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(workOrder.Summary))
        {
            errors.Add(S["Say what the work is."]);
        }

        if (string.IsNullOrEmpty(workOrder.TypeId) || await _types.FindByIdAsync(workOrder.TypeId, cancellationToken) is null)
        {
            errors.Add(S["Choose the work order's type."]);
        }

        if (!Enum.IsDefined(workOrder.Priority))
        {
            errors.Add(S["Choose a priority from the list."]);
        }

        if (IsOutsideCalendar(workOrder.EarliestUtc) || IsOutsideCalendar(workOrder.LatestUtc))
        {
            errors.Add(S["Choose visit dates between the years {0} and {1}.", FirstYear, LastYear]);
        }

        if (workOrder.EarliestUtc > workOrder.LatestUtc)
        {
            errors.Add(S["The latest visit can't come before the earliest."]);
        }

        if (workOrder.Lines.Any(line => string.IsNullOrWhiteSpace(line.Description) || line.QuantityEstimated < 0 || line.UnitPrice < 0))
        {
            errors.Add(S["Each line needs a description, and its quantity and price can't be negative."]);
        }

        return errors;
    }

    private static bool IsOutsideCalendar(DateTime? date)
        => date is { Year: < FirstYear or > LastYear };

    // A locked, gap-free sequence. A site that numbered its work orders before the sequence carries on after its highest
    // number.
    private Task<string> NextNumberAsync(CancellationToken cancellationToken)
        => _numberSequence.NextAsync(WorkOrdersConstants.NumberSeries, WorkOrdersConstants.NumberPrefix, 6, new NumberSequenceOptions
        {
            SeedAsync = async token =>
            {
                var numbers = await _session.QueryIndex<WorkOrderIndex>(index => index.Number.StartsWith(WorkOrdersConstants.NumberPrefix), collection: WorkOrdersConstants.CollectionName).ListAsync(token);

                return NumberSequenceExtensions.HighestNumber(numbers.Select(index => index.Number), WorkOrdersConstants.NumberPrefix);
            },
        }, cancellationToken);

    private async Task NotifyAsync(WorkOrder workOrder, string eventName, IReadOnlyDictionary<string, object> detail, CancellationToken cancellationToken)
    {
        foreach (var observer in _observers)
        {
            await observer.OnEventAsync(workOrder, eventName, detail ?? new Dictionary<string, object>(), cancellationToken);
        }
    }

    // Notes and history are entries on the work order's timeline: what someone wrote is a note, what happened is an
    // event. The actor is the name of who did it, as the callers pass it.
    private async Task<IReadOnlyList<string>> NoteAsync(WorkOrder workOrder, string actor, string text, string kind = TimelineConstants.Kinds.Event)
    {
        var result = await _timeline.AddAsync(new TimelineEntry
        {
            Subject = WorkOrderServiceLevels.SubjectOf(workOrder),
            Kind = kind,
            Visibility = TimelineVisibility.Internal,
            AuthorName = actor,
            Body = text,
            CreatedUtc = _clock.UtcNow,
        });

        return result.Errors;
    }

    private static string Label(WorkOrderStatus status, WorkOrderSubStatus subStatus)
        => subStatus is null ? status.Text() : $"{status.Text()} ({subStatus.Name})";

    private static WorkOrderLine Copy(WorkOrderLine line) => new()
    {
        Id = CrestApps.Core.UniqueId.GenerateId(),
        Kind = line.Kind,
        ProductId = line.ProductId,
        StockItemId = line.StockItemId,
        Description = line.Description,
        QuantityEstimated = line.QuantityEstimated,
        UnitPrice = line.UnitPrice,
        Billable = line.Billable,
    };
}
