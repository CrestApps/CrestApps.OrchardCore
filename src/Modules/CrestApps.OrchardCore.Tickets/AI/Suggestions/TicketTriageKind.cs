using CrestApps.Core;
using OrchardCore.Security.Permissions;
using System.Security.Claims;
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
using OrchardCore.Entities;
using OrchardCore.Localization;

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
/// Ticket triage: the category, priority and desk a model suggests for a ticket, with its confidence. A person accepts
/// it, or, when the desk sets a threshold and the model is at least that sure, a rule applies the category and the priority
/// on its own: without a person a ticket never moves to another desk and never gets the top priority, as a ticket's own
/// words could otherwise send it where the wrong people read it or ahead of every other. Either way the suggestion records
/// what was changed so it can be undone.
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

        return await _reader.FindAsync(context.SubjectId, context.User, TicketOperation.Edit, cancellationToken) is not null;
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionResult> SuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (await _reader.FindAsync(context, TicketOperation.Edit, cancellationToken) is not { } ticket)
        {
            return AISuggestionResult.Fail(S["The ticket doesn't exist, or you may not change it."]);
        }

        // Without the access check (an AI tool's), every desk is offered, as to a rule.
        return await TriageAsync(ticket, context.User, context.CheckAccess ? context.User : null, context.AllowAutoApply, cancellationToken);
    }

    /// <summary>
    /// Triages a ticket for a rule, such as a workflow when a ticket arrives: with every desk to choose from, kept under
    /// the site, and applied on its own, without its desk or the top priority, when the desk's threshold allows.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The suggestion, or why there is none.</returns>
    public async Task<AISuggestionResult> TriageForRuleAsync(string ticketId, CancellationToken cancellationToken = default)
        => await _tickets.GetAsync(ticketId) is { } ticket
            ? await TriageAsync(ticket, null, deskUser: null, allowAutoApply: true, cancellationToken)
            : AISuggestionResult.Fail(S["The ticket doesn't exist."]);

    // The user is who asks; the desk user, whose desks are offered, is null for every desk.
    private async Task<AISuggestionResult> TriageAsync(ContentItem ticket, ClaimsPrincipal user, ClaimsPrincipal deskUser, bool allowAutoApply, CancellationToken cancellationToken)
    {
        var options = await OptionsAsync(ticket, deskUser, cancellationToken);
        var read = await _reader.ReadAsync(ticket, cancellationToken: cancellationToken);
        var request = new AISuggestionRequest
        {
            Kind = KindName,
            Subject = new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId),
            UserId = user is null ? AISuggestionsConstants.SiteUserId : AISuggestionUsersOf(user),
            TemplateId = TicketAIComposer.TriageTemplate,
            Input = TicketAIComposer.TriageInput(read, options),
            Read = answer => TicketAIComposer.ReadTriage(answer, options, S["The AI model's triage couldn't be read. Try again."]),
        };

        var result = await _suggestions.SuggestAsync(request, cancellationToken);

        if (!result.Succeeded || !allowAutoApply)
        {
            return result;
        }

        // A desk that sets a threshold lets a sure enough triage apply itself; it is recorded as applied by a rule.
        var desk = await _desks.FindByIdAsync(ticket.GetOrCreate<TicketPart>().DeskId, cancellationToken);
        var threshold = desk?.TryGet<TicketDeskTriageSettings>(out var settings) == true ? settings.AutoApplyConfidence : null;

        if (threshold is null || result.Suggestion.Confidence is not { } confidence || confidence < threshold)
        {
            return result;
        }

        var (update, left) = await UnattendedAsync(result.Suggestion, ticket.ContentItemId, cancellationToken);

        // Nothing a rule may set: the suggestion waits for a person.
        if (update is null)
        {
            return result;
        }

        var reason = Sentence(S["Applied by AI triage ({0:P0} sure).", confidence], left);
        var applied = await ApplyAsync(result.Suggestion, ticket.ContentItemId, update, TicketActor.Site, reason, cancellationToken);

        if (!applied.Succeeded)
        {
            return result;
        }

        return await _suggestions.DecideAsync(result.Suggestion.ItemId, new AISuggestionDecision
        {
            Status = AISuggestionStatus.AutoApplied,
            Note = Sentence(S["Applied on its own: the model was {0:P0} sure; the desk applies at {1:P0}.", confidence, threshold.Value], left),
            Result = WithApplied(result.Suggestion.Result, applied.Result),
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionApplyResult> AcceptAsync(AISuggestion suggestion, ClaimsPrincipal user, string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(suggestion);

        if (await _reader.FindAsync(suggestion.Subject.Id, user, TicketOperation.Edit, cancellationToken) is not { } ticket)
        {
            return AISuggestionApplyResult.Fail(S["The ticket doesn't exist, or you may not change it."]);
        }

        var deskId = AISuggestionGuards.String(suggestion.Result, "desk");

        // A person may move the ticket only to a desk they may file in.
        if (deskId is not null
            && (await _desks.FindByIdAsync(deskId, cancellationToken) is not { } desk || !await _authorizationService.AuthorizeAsync(user, TicketsPermissions.ForDesk(TicketOperation.Reply, desk))))
        {
            deskId = null;
        }

        var update = new TicketUpdate
        {
            CategoryId = AISuggestionGuards.String(suggestion.Result, "category"),
            PriorityId = AISuggestionGuards.String(suggestion.Result, "priority"),
            DeskId = deskId,
        };

        return await ApplyAsync(suggestion, ticket.ContentItemId, update, TicketActor.User(AISuggestionUsersOf(user), user.Identity?.Name), S["Triage suggested by AI, accepted."], cancellationToken);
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

        var result = await _tickets.UpdateAsync(suggestion.Subject.Id, new TicketUpdate
        {
            // Only what the triage changed is recorded, and a ticket that had no category gets none again (empty clears it).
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

    // What a rule may set of a triage, null when that changes nothing, and what it leaves for a person: the desk, and the
    // top priority of the site.
    private async Task<(TicketUpdate Update, IReadOnlyList<string> Left)> UnattendedAsync(AISuggestion suggestion, string ticketId, CancellationToken cancellationToken)
    {
        var part = (await _tickets.GetAsync(ticketId)).GetOrCreate<TicketPart>();
        var categoryId = Changed("category", part.CategoryId);
        var priorityId = Changed("priority", part.PriorityId);
        var deskId = Changed("desk", part.DeskId);
        var left = new List<string>();

        if (deskId is not null)
        {
            left.Add(S["The desk {0} waits for a person.", AISuggestionGuards.String(suggestion.Result, "deskName") ?? deskId]);
        }

        if (priorityId is not null)
        {
            var priorities = await _priorities.GetAllAsync(cancellationToken);
            var priority = priorities.FirstOrDefault(candidate => candidate.ItemId == priorityId);

            if (priority is null || priority.Rank >= priorities.Max(candidate => candidate.Rank))
            {
                left.Add(S["The priority {0} waits for a person.", AISuggestionGuards.String(suggestion.Result, "priorityName") ?? priorityId]);
                priorityId = null;
            }
        }

        return (categoryId is null && priorityId is null ? null : new TicketUpdate { CategoryId = categoryId, PriorityId = priorityId }, left);

        // What the triage suggests for a field, null when the ticket has it already.
        string Changed(string name, string current)
            => AISuggestionGuards.String(suggestion.Result, name) is { } value && value != current ? value : null;
    }

    private static string Sentence(string first, IReadOnlyList<string> others)
        => string.Join(" ", [first, .. others]);

    private async Task<AISuggestionApplyResult> ApplyAsync(AISuggestion suggestion, string ticketId, TicketUpdate update, TicketActor actor, string reason, CancellationToken cancellationToken)
    {
        var part = (await _tickets.GetAsync(ticketId)).GetOrCreate<TicketPart>();
        var previous = new JsonObject();

        // Undo puts back only what this changes, so it never moves what a person set.
        if (update.CategoryId is not null && update.CategoryId != part.CategoryId)
        {
            previous["category"] = part.CategoryId;
        }

        if (update.PriorityId is not null && update.PriorityId != part.PriorityId)
        {
            previous["priority"] = part.PriorityId;
        }

        if (update.DeskId is not null && update.DeskId != part.DeskId)
        {
            previous["desk"] = part.DeskId;
        }

        update.Reason = reason;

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

    private static JsonObject WithApplied(JsonObject result, JsonObject applied)
    {
        var value = result?.DeepClone() as JsonObject ?? [];
        value["applied"] = applied?.DeepClone();

        return value;
    }

    internal static string AISuggestionUsersOf(ClaimsPrincipal user)
        => user?.FindFirstValue(ClaimTypes.NameIdentifier);
}

/// <summary>
/// The AI triage settings of a desk, kept in its properties: from which confidence a triage applies itself.
/// </summary>
public sealed class TicketDeskTriageSettings
{
    /// <summary>
    /// Gets or sets the confidence, from 0 to 1, from which a triage applies itself, or <see langword="null"/> to always
    /// wait for a person.
    /// </summary>
    public decimal? AutoApplyConfidence { get; set; }
}
