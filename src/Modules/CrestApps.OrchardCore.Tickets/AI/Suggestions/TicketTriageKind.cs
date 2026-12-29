using System.Security.Claims;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Core.AI;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tickets.AI.Suggestions;

/// <summary>
/// The base of the ticket suggestion kinds: about a ticket, opened on the ticket's page.
/// </summary>
public abstract class TicketSuggestionKind : AISuggestionKindBase
{
    /// <inheritdoc/>
    public override string SubjectKind
        => TicketsConstants.RecordKind;

    /// <inheritdoc/>
    public override Permission ToolPermission
        => TicketsPermissions.ViewAssignedTickets;

    /// <inheritdoc/>
    public override IDictionary<string, object> GetSubjectRoute(RecordRef subject)
        => subject.IsEmpty
            ? null
            : new Dictionary<string, object>
            {
                ["area"] = TicketsConstants.Features.Tickets,
                ["controller"] = "Tickets",
                ["action"] = "Display",
                ["id"] = subject.Id,
            };

    /// <summary>
    /// The route of a ticket.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <returns>The route values.</returns>
    protected IDictionary<string, object> TicketRoute(string ticketId)
        => GetSubjectRoute(new RecordRef(TicketsConstants.RecordKind, ticketId));
}

/// <summary>
/// Ticket triage: the category, priority and desk the desk's AI assistant suggests for a ticket, with its confidence. A
/// person accepts it; for the workflow task, the desk's settings say what is set without one. Either way the suggestion
/// records what was changed so it can be undone.
/// </summary>
public sealed class TicketTriageKind : TicketSuggestionKind
{
    /// <summary>The kind's name.</summary>
    public const string KindName = "TicketTriage";

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<TicketTriageKind>("Ticket triage");

    private readonly TicketAIReader _reader;
    private readonly ITicketService _tickets;
    private readonly ITicketCategoryService _categories;
    private readonly ICatalog<TicketPriority> _priorities;
    private readonly ICatalog<TicketDesk> _desks;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAISuggestionService _suggestions;
    private readonly TicketAssistant _assistant;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketTriageKind"/> class.
    /// </summary>
    public TicketTriageKind(
        TicketAIReader reader,
        ITicketService tickets,
        ITicketCategoryService categories,
        ICatalog<TicketPriority> priorities,
        ICatalog<TicketDesk> desks,
        IAuthorizationService authorizationService,
        IAISuggestionService suggestions,
        TicketAssistant assistant,
        IServiceProvider services,
        IStringLocalizer<TicketTriageKind> stringLocalizer)
    {
        _reader = reader;
        _tickets = tickets;
        _categories = categories;
        _priorities = priorities;
        _desks = desks;
        _authorizationService = authorizationService;
        _suggestions = suggestions;
        _assistant = assistant;
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override string Name => KindName;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource DisplayName => _displayName;

    /// <inheritdoc/>
    public override string ToolDescription => "Suggests the category, priority and desk of a ticket, with how sure the model is.";

    /// <inheritdoc/>
    public override async Task<bool> CanSuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await _reader.CanAskAsync(context, TicketOperation.Edit, cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionResult> SuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (await _reader.FindAsync(context.SubjectId, context.User, TicketOperation.Edit, cancellationToken) is not { } ticket)
        {
            return AISuggestionResult.Fail(S["The ticket doesn't exist, or you may not change it."]);
        }

        return await TriageAsync(ticket, context.User, cancellationToken);
    }

    /// <summary>
    /// Triages a ticket for the <b>Triage Ticket With AI</b> workflow task: with every desk to choose from, kept under the
    /// site and noted on the ticket. What it sets on its own is the desk's choice: the priority when the desk lets a
    /// triage set it, within the assistant's limit (<see cref="TicketAssistant.PriorityToApply"/>), and the category and
    /// the desk when the model is as sure as the desk asks.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The suggestion, or why there is none, and the note it left on the ticket.</returns>
    public async Task<(AISuggestionResult Result, string Note)> TriageForRuleAsync(string ticketId, CancellationToken cancellationToken = default)
    {
        if (await _tickets.GetAsync(ticketId) is not { } ticket)
        {
            return (AISuggestionResult.Fail(S["The ticket doesn't exist."]), null);
        }

        // Read before the triage moves the ticket to another desk.
        var settings = await _assistant.SettingsAsync(ticket);
        var result = await TriageAsync(ticket, user: null, cancellationToken);

        return result.Succeeded
            ? await ApplyForRuleAsync(ticket, settings, result.Suggestion, cancellationToken)
            : (result, null);
    }

    private async Task<(AISuggestionResult Result, string Note)> ApplyForRuleAsync(ContentItem ticket, TicketDeskAISettings settings, AISuggestion suggestion, CancellationToken cancellationToken)
    {
        var part = ticket.GetOrCreate<TicketPart>();
        var value = suggestion.Result ?? [];
        var priorities = (await _priorities.GetAllAsync(cancellationToken)).ToList();
        var priorityId = AISuggestionGuards.String(value, "priority");
        var (priority, refused) = await _assistant.PriorityToSetAsync(ticket, settings, priorities.FirstOrDefault(item => item.ItemId == priorityId), priorities);

        var categoryId = Changed(AISuggestionGuards.String(value, "category"), part.CategoryId);
        var deskId = Changed(AISuggestionGuards.String(value, "desk"), part.DeskId);
        var filing = categoryId is not null || deskId is not null;
        var sure = settings?.AutoApplyConfidence is { } threshold && suggestion.Confidence is { } confidence && confidence >= threshold;
        var update = new TicketUpdate
        {
            PriorityId = priority?.ItemId,
            CategoryId = sure ? categoryId : null,
            DeskId = sure ? deskId : null,
            Reason = S["Set by AI triage."],
        };
        var previous = Previous(part, update);
        var decided = previous.Count > 0 && (sure || !filing);

        if (previous.Count > 0)
        {
            var updated = await _tickets.UpdateAsync(ticket.ContentItemId, update, _assistant.Actor(), cancellationToken);

            if (!updated.Succeeded)
            {
                decided = false;
                sure = false;
            }
        }

        var note = new StringBuilder(_assistant.TriageNote(AISuggestionGuards.String(value, "summary") ?? suggestion.Text, AISuggestionGuards.String(value, "priorityName"), refused));

        if (AISuggestionGuards.String(value, "categoryName") is { } category)
        {
            note.AppendLine().Append(S["Suggested category: {0}.", category]);
        }

        if (AISuggestionGuards.String(value, "deskName") is { } desk)
        {
            note.AppendLine().Append(S["Suggested desk: {0}.", desk]);
        }

        if (filing)
        {
            note.AppendLine().Append(sure
                ? S["The category and desk were set: the model was {0:P0} sure.", suggestion.Confidence ?? 0]
                : S["The category and desk wait for an agent to accept them under AI suggestions."]);
        }

        note.AppendLine().Append(S["AI suggestion {0}.", suggestion.ItemId]);

        var text = note.ToString();

        await _assistant.AddNoteAsync(ticket, text, cancellationToken);

        // While a person still has the category or the desk to decide, the suggestion waits for them.
        if (!decided)
        {
            return (new AISuggestionResult { Suggestion = suggestion }, text);
        }

        var applied = await _suggestions.DecideAsync(suggestion.ItemId, new AISuggestionDecision
        {
            Status = AISuggestionStatus.AutoApplied,
            Note = S["Set on its own, as the ticket's desk allows: the model was {0:P0} sure.", suggestion.Confidence ?? 0],
            Result = WithApplied(suggestion.Result, new JsonObject { ["previous"] = previous }),
        }, cancellationToken);

        return (applied, text);
    }

    // The user is who asks, whose desks are offered; null for a rule, which may choose any desk.
    private async Task<AISuggestionResult> TriageAsync(ContentItem ticket, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await _reader.ModelAsync(ticket, cancellationToken) is not { } model)
        {
            return AISuggestionResult.Fail(S["This ticket's desk has no AI assistant."]);
        }

        var options = await OptionsAsync(ticket, user, cancellationToken);
        var read = await _reader.ReadAsync(ticket, cancellationToken: cancellationToken);
        var request = new AISuggestionRequest
        {
            Kind = KindName,
            Subject = new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId),
            UserId = user is null ? AISuggestionsConstants.SiteUserId : AISuggestionUsersOf(user),
            Model = model,
            TemplateId = TicketAIComposer.TriageTemplate,
            Input = TicketAIComposer.TriageInput(read, options),
            Read = answer => TicketAIComposer.ReadTriage(answer, options, S["The AI model's triage couldn't be read. Try again."]),
        };

        request.Arguments["SummaryRule"] = TicketAssistant.TriageSummaryRule;
        request.Arguments["PriorityRule"] = TicketAssistant.TriagePriorityRule;

        return await _suggestions.SuggestAsync(request, cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionApplyResult> AcceptAsync(AISuggestion suggestion, ClaimsPrincipal user, string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(suggestion);

        if (await _reader.FindAsync(suggestion.Subject.Id, user, TicketOperation.Edit, cancellationToken) is not { } ticket)
        {
            return AISuggestionApplyResult.Fail(S["The ticket doesn't exist, or you may not change it."]);
        }

        return await ApplyAsync(suggestion, ticket.ContentItemId, user, TicketActor.User(AISuggestionUsersOf(user), user.Identity?.Name), S["Triage suggested by AI, accepted."], cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task<string> UndoAsync(AISuggestion suggestion, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(suggestion);

        if (await _reader.FindAsync(suggestion.Subject.Id, user, TicketOperation.Edit, cancellationToken) is null)
        {
            return S["The ticket doesn't exist, or you may not change it."];
        }

        if (suggestion.Result?["applied"]?["previous"] is not JsonObject previous)
        {
            return S["Nothing was recorded to put back."];
        }

        // Only what the triage changed is recorded, so later changes by a person to the rest stay.
        var result = await _tickets.UpdateAsync(suggestion.Subject.Id, new TicketUpdate
        {
            CategoryId = previous.ContainsKey("category") ? AISuggestionGuards.String(previous, "category") ?? string.Empty : null,
            PriorityId = AISuggestionGuards.String(previous, "priority"),
            DeskId = AISuggestionGuards.String(previous, "desk"),
            Reason = S["AI triage undone."],
        }, TicketActor.User(AISuggestionUsersOf(user), user.Identity?.Name), cancellationToken);

        return result.Succeeded ? null : string.Join(" ", result.Errors);
    }

    /// <summary>
    /// The labels a user may choose for a ticket: its type's categories, every priority, and the desks they may file in.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="user">The user, or <see langword="null"/> for a rule.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The labels.</returns>
    public async Task<TicketTriageOptions> OptionsAsync(ContentItem ticket, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var options = new TicketTriageOptions
        {
            Categories = [.. (await _categories.ListAsync(ticket.ContentType, cancellationToken: cancellationToken)).Select(category => new TicketAIOption(category.Id, category.PathText ?? category.Name))],
            Priorities = [.. (await _priorities.GetAllAsync(cancellationToken)).OrderBy(priority => priority.Rank).Select(priority => new TicketAIOption(priority.ItemId, priority.Name))],
        };

        foreach (var desk in (await _desks.GetAllAsync(cancellationToken)).OrderBy(desk => desk.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            // A rule may choose any desk; a person only those they may file in.
            if (user is null || await _authorizationService.AuthorizeAsync(user, TicketsPermissions.ForDesk(TicketOperation.Reply, desk)))
            {
                options.Desks.Add(new TicketAIOption(desk.ItemId, desk.Name));
            }
        }

        return options;
    }

    private async Task<AISuggestionApplyResult> ApplyAsync(AISuggestion suggestion, string ticketId, ClaimsPrincipal user, TicketActor actor, string reason, CancellationToken cancellationToken)
    {
        var ticket = await _tickets.GetAsync(ticketId);
        var part = ticket.GetOrCreate<TicketPart>();
        var value = suggestion.Result ?? [];
        var deskId = AISuggestionGuards.String(value, "desk");

        // A person may move the ticket only to a desk they may file in.
        if (user is not null && deskId is not null
            && (await _desks.FindByIdAsync(deskId, cancellationToken) is not { } desk || !await _authorizationService.AuthorizeAsync(user, TicketsPermissions.ForDesk(TicketOperation.Reply, desk))))
        {
            deskId = null;
        }

        var update = new TicketUpdate
        {
            CategoryId = Changed(AISuggestionGuards.String(value, "category"), part.CategoryId),
            PriorityId = Changed(AISuggestionGuards.String(value, "priority"), part.PriorityId),
            DeskId = Changed(deskId, part.DeskId),
            Reason = reason,
        };
        var previous = Previous(part, update);
        var result = await _tickets.UpdateAsync(ticketId, update, actor, cancellationToken);

        if (!result.Succeeded)
        {
            return AISuggestionApplyResult.Fail(string.Join(" ", result.Errors));
        }

        // The ticket's history says the triage came from AI, with the suggestion to audit it.
        if (_services.GetService<ITimelineService>() is { } timeline)
        {
            await timeline.AddAsync(new TimelineEntry
            {
                Subject = new RecordRef(TicketsConstants.RecordKind, ticketId),
                Kind = TicketsConstants.EntryKinds.Note,
                Visibility = TimelineVisibility.Internal,
                AuthorName = actor.Name ?? S["AI triage"],
                Author = actor.Party,
                Body = S["{0} ({1}). Suggestion {2}.", reason, suggestion.Text, suggestion.ItemId],
            }, cancellationToken);
        }

        return new AISuggestionApplyResult
        {
            Route = TicketRoute(ticketId),
            Result = new JsonObject { ["previous"] = previous },
        };
    }

    private static string Changed(string suggestedId, string currentId)
        => suggestedId is null || string.Equals(suggestedId, currentId, StringComparison.Ordinal) ? null : suggestedId;

    // What an update replaces, for undoing it.
    private static JsonObject Previous(TicketPart part, TicketUpdate update)
    {
        var previous = new JsonObject();

        if (update.CategoryId is not null)
        {
            previous["category"] = part.CategoryId;
        }

        if (update.PriorityId is not null)
        {
            previous["priority"] = part.PriorityId;
        }

        if (update.DeskId is not null)
        {
            previous["desk"] = part.DeskId;
        }

        return previous;
    }

    private static JsonObject WithApplied(JsonObject result, JsonObject applied)
    {
        var value = result?.DeepClone() as JsonObject ?? [];
        value["applied"] = applied?.DeepClone();

        return value;
    }

    internal static string AISuggestionUsersOf(ClaimsPrincipal user)
        => user?.FindFirstValue(ClaimTypes.NameIdentifier);
}
