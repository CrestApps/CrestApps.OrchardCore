using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Tickets.Services;

namespace CrestApps.OrchardCore.Tickets.Core.AI;

/// <summary>
/// Builds what an AI model reads for a ticket suggestion and reads what it answers. It is where the guardrails of
/// ticket suggestions live: a viewer reads only the messages and sources they may see, a reply to the customer never
/// reads internal notes or internal sources, sources of another account are never read, and citations the model
/// invents are dropped.
/// </summary>
public static class TicketAIComposer
{
    /// <summary>The prompt template of a triage.</summary>
    public const string TriageTemplate = "tickets-triage";

    /// <summary>The prompt template of a summary.</summary>
    public const string SummaryTemplate = "tickets-summary";

    /// <summary>The prompt template of a suggested resolution.</summary>
    public const string ResolutionTemplate = "tickets-suggested-resolution";

    /// <summary>The prompt template of a draft reply.</summary>
    public const string ReplyTemplate = "tickets-draft-reply";

    /// <summary>
    /// Returns whether a viewer may read a source for a ticket: a global public source always; an internal one only an
    /// agent, and never for the customer; an account's source only when it is the ticket's account and the viewer sees
    /// that account. A source of another account is never read, even by an agent who may open it: a suggestion for one
    /// customer never quotes another.
    /// </summary>
    /// <param name="viewer">The viewer.</param>
    /// <param name="ticketAccountId">The ticket's account.</param>
    /// <param name="source">The source.</param>
    /// <param name="customerFacing">Whether the customer reads the result.</param>
    /// <returns><see langword="true"/> when it may be read.</returns>
    public static bool CanRead(TicketAIViewer viewer, string ticketAccountId, TicketAISource source, bool customerFacing)
    {
        ArgumentNullException.ThrowIfNull(viewer);

        if (source is null)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(source.AccountId)
            && (!string.Equals(source.AccountId, ticketAccountId, StringComparison.Ordinal) || !viewer.SeesAccount(source.AccountId)))
        {
            return false;
        }

        return source.Visibility switch
        {
            TicketAISourceVisibility.Internal => viewer.SeesInternal && !customerFacing,
            TicketAISourceVisibility.Account => !string.IsNullOrEmpty(source.AccountId) || viewer.SeesInternal,
            _ => true,
        };
    }

    /// <summary>
    /// Keeps the sources a viewer may read, at most <paramref name="take"/>.
    /// </summary>
    /// <param name="viewer">The viewer.</param>
    /// <param name="ticketAccountId">The ticket's account.</param>
    /// <param name="sources">The sources found.</param>
    /// <param name="customerFacing">Whether the customer reads the result.</param>
    /// <param name="take">How many at most.</param>
    /// <returns>The sources.</returns>
    public static IReadOnlyList<TicketAISource> Readable(TicketAIViewer viewer, string ticketAccountId, IEnumerable<TicketAISource> sources, bool customerFacing, int take = 5)
        => [.. (sources ?? [])
            .Where(source => CanRead(viewer, ticketAccountId, source, customerFacing))
            .GroupBy(source => source.Id, StringComparer.Ordinal)
            .Select(group => group.First())
            .Take(Math.Max(1, take))];

    /// <summary>
    /// Keeps the messages a viewer may read: internal notes only for an agent, and never for the customer.
    /// </summary>
    /// <param name="viewer">The viewer.</param>
    /// <param name="thread">The messages.</param>
    /// <param name="customerFacing">Whether the customer reads the result.</param>
    /// <returns>The messages, oldest first.</returns>
    public static IReadOnlyList<TicketAIMessage> Readable(TicketAIViewer viewer, IEnumerable<TicketAIMessage> thread, bool customerFacing)
    {
        ArgumentNullException.ThrowIfNull(viewer);

        return [.. (thread ?? [])
            .Where(message => !string.IsNullOrWhiteSpace(message.Text))
            .Where(message => !message.Internal || viewer.SeesInternal && !customerFacing)
            .OrderBy(message => message.SentUtc)];
    }

    /// <summary>
    /// Writes the input of a triage: the new ticket's subject, request and channel, and the labels to choose from.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="options">The labels.</param>
    /// <returns>The input.</returns>
    public static string TriageInput(TicketAITicket ticket, TicketTriageOptions options)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        ArgumentNullException.ThrowIfNull(options);

        // A triage reads only what the requester wrote: no internal note, no other record.
        var request = ticket.Thread.Where(message => !message.Internal && message.FromCustomer).OrderBy(message => message.SentUtc).FirstOrDefault()
            ?? ticket.Thread.Where(message => !message.Internal).OrderBy(message => message.SentUtc).FirstOrDefault();

        return AISuggestionGuards.ToInput(new
        {
            ticket = new { subject = ticket.Subject, request = request?.Text, channel = ticket.Channel },
            categories = options.Categories.Select(option => new { id = option.Id, name = option.Name }),
            priorities = options.Priorities.Select(option => new { id = option.Id, name = option.Name }),
            priorityGuide = options.PriorityGuide,
            desks = options.Desks.Select(option => new { id = option.Id, name = option.Name }),
            deskGuide = options.DeskGuide,
        });
    }

    /// <summary>
    /// Reads a triage: a category, a priority and a desk among the options, with a confidence. A label outside the
    /// options is left empty, and the confidence drops with it.
    /// </summary>
    /// <param name="answer">The model's answer.</param>
    /// <param name="options">The labels it could choose from.</param>
    /// <param name="unreadable">The error when the answer holds no triage.</param>
    /// <returns>The reading.</returns>
    public static AISuggestionReading ReadTriage(string answer, TicketTriageOptions options, string unreadable)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (AISuggestionGuards.ReadJsonObject(answer) is not { } value)
        {
            return new AISuggestionReading { Error = unreadable };
        }

        var category = Match(AISuggestionGuards.String(value, "category"), options.Categories);
        var priority = Match(AISuggestionGuards.String(value, "priority"), options.Priorities);
        var desk = Match(AISuggestionGuards.String(value, "desk"), options.Desks);

        if (category is null && priority is null && desk is null)
        {
            return new AISuggestionReading { Error = unreadable };
        }

        var confidence = AISuggestionGuards.Confidence(value) ?? 0.5m;
        var missing = (category is null ? 1 : 0) + (priority is null ? 1 : 0) + (desk is null ? 1 : 0);

        // A label the model made up is not applied; the triage as a whole is less sure.
        confidence = Math.Round(confidence * (3 - missing) / 3, 4);

        var reason = AISuggestionGuards.String(value, "reason");
        var summary = AISuggestionGuards.String(value, "summary");

        return new AISuggestionReading
        {
            Confidence = confidence,
            Text = string.Join(Environment.NewLine, new[]
            {
                summary,
                category is null ? null : $"Category: {category.Name}",
                priority is null ? null : $"Priority: {priority.Name}",
                desk is null ? null : $"Desk: {desk.Name}",
                reason,
            }.Where(line => !string.IsNullOrEmpty(line))),
            Result = new JsonObject
            {
                ["summary"] = summary,
                ["category"] = category?.Id,
                ["categoryName"] = category?.Name,
                ["priority"] = priority?.Id,
                ["priorityName"] = priority?.Name,
                ["desk"] = desk?.Id,
                ["deskName"] = desk?.Name,
                ["reason"] = reason,
            },
        };
    }

    /// <summary>
    /// Writes the input of a summary: the messages the viewer may read.
    /// </summary>
    /// <param name="viewer">The viewer.</param>
    /// <param name="ticket">The ticket.</param>
    /// <returns>The input.</returns>
    public static string SummaryInput(TicketAIViewer viewer, TicketAITicket ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        return AISuggestionGuards.ToInput(new
        {
            ticket = new { number = ticket.Number, subject = ticket.Subject, status = ticket.Status },
            thread = Readable(viewer, ticket.Thread, customerFacing: false).Select(Message),
        });
    }

    /// <summary>
    /// Reads a summary: what happened and the next step.
    /// </summary>
    /// <param name="answer">The model's answer.</param>
    /// <param name="nextStepLabel">The label of the next step, such as "Next step".</param>
    /// <returns>The reading.</returns>
    public static AISuggestionReading ReadSummary(string answer, string nextStepLabel)
    {
        var value = AISuggestionGuards.ReadJsonObject(answer);
        var summary = AISuggestionGuards.String(value, "summary") ?? answer?.Trim();
        var nextStep = AISuggestionGuards.String(value, "nextStep");

        return new AISuggestionReading
        {
            Text = nextStep is null ? summary : $"{summary}{Environment.NewLine}{Environment.NewLine}{nextStepLabel}: {nextStep}",
            Result = new JsonObject { ["summary"] = summary, ["nextStep"] = nextStep },
        };
    }

    /// <summary>
    /// Writes the input of a suggested resolution: the request the viewer may read and the sources they may read.
    /// </summary>
    /// <param name="viewer">The viewer.</param>
    /// <param name="ticket">The ticket.</param>
    /// <param name="sources">The sources the viewer may read.</param>
    /// <returns>The input.</returns>
    public static string ResolutionInput(TicketAIViewer viewer, TicketAITicket ticket, IReadOnlyList<TicketAISource> sources)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        return AISuggestionGuards.ToInput(new
        {
            ticket = new { subject = ticket.Subject },
            thread = Readable(viewer, ticket.Thread, customerFacing: false).Select(Message),
            sources = (sources ?? []).Select(Source),
        });
    }

    /// <summary>
    /// Reads a suggested resolution: the steps and the sources cited. A citation that is not one of the sources given is
    /// dropped; with none left, the text says nothing matching was found.
    /// </summary>
    /// <param name="answer">The model's answer.</param>
    /// <param name="sources">The sources the model was given.</param>
    /// <param name="nothingFound">What to say when no source fits.</param>
    /// <returns>The reading.</returns>
    public static AISuggestionReading ReadResolution(string answer, IReadOnlyList<TicketAISource> sources, string nothingFound)
    {
        var value = AISuggestionGuards.ReadJsonObject(answer);
        var cited = Cited(value, sources);
        var text = AISuggestionGuards.String(value, "answer");

        if (cited.Count == 0)
        {
            text = string.IsNullOrEmpty(text) ? nothingFound : nothingFound + Environment.NewLine + Environment.NewLine + text;
        }

        return new AISuggestionReading
        {
            Text = text,
            Result = new JsonObject { ["citations"] = Citations(cited) },
        };
    }

    /// <summary>
    /// Writes the input of a draft reply to the customer: the public messages only, the sources the customer may read,
    /// and the tone and language.
    /// </summary>
    /// <param name="viewer">The viewer.</param>
    /// <param name="ticket">The ticket.</param>
    /// <param name="sources">The sources the customer may read.</param>
    /// <param name="tone">The tone, such as friendly or formal.</param>
    /// <param name="language">The language of the reply, as an ISO 639-1 code.</param>
    /// <returns>The input.</returns>
    public static string ReplyInput(TicketAIViewer viewer, TicketAITicket ticket, IReadOnlyList<TicketAISource> sources, string tone, string language)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        return AISuggestionGuards.ToInput(new
        {
            ticket = new { subject = ticket.Subject },
            thread = Readable(viewer, ticket.Thread, customerFacing: true).Select(Message),
            sources = (sources ?? []).Select(Source),
            tone,
            language,
        });
    }

    /// <summary>
    /// Reads a draft reply: its text, the sources cited and its language. A citation that is not one of the sources given
    /// is dropped.
    /// </summary>
    /// <param name="answer">The model's answer.</param>
    /// <param name="sources">The sources the model was given.</param>
    /// <param name="language">The language asked for.</param>
    /// <param name="unreadable">The error when the answer holds no reply.</param>
    /// <returns>The reading.</returns>
    public static AISuggestionReading ReadReply(string answer, IReadOnlyList<TicketAISource> sources, string language, string unreadable)
    {
        var value = AISuggestionGuards.ReadJsonObject(answer);
        var reply = value is null ? answer?.Trim() : AISuggestionGuards.String(value, "reply");

        if (string.IsNullOrWhiteSpace(reply))
        {
            return new AISuggestionReading { Error = unreadable };
        }

        return new AISuggestionReading
        {
            Text = reply,
            Result = new JsonObject
            {
                ["citations"] = Citations(Cited(value, sources)),
                ["language"] = AISuggestionGuards.String(value, "language") ?? language,
                ["sent"] = false,
            },
        };
    }

    /// <summary>
    /// The names and e-mail addresses of the customers of a thread, which an article must not hold.
    /// </summary>
    /// <param name="thread">The messages.</param>
    /// <param name="requesterName">The requester's name, when known.</param>
    /// <returns>The terms to remove.</returns>
    public static IReadOnlyList<string> PersonalTerms(IEnumerable<TicketAIMessage> thread, string requesterName = null)
    {
        var terms = new List<string>();

        foreach (var message in thread ?? [])
        {
            if (message.FromCustomer && !string.IsNullOrWhiteSpace(message.Author))
            {
                terms.Add(message.Author.Trim());
            }

            terms.AddRange(AISuggestionGuards.FindEmailAddresses(message.Text));
        }

        if (!string.IsNullOrWhiteSpace(requesterName))
        {
            terms.Add(requesterName.Trim());
        }

        return [.. terms.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// How many words of four letters or more two texts share, to rank candidate sources before the model reads them.
    /// </summary>
    /// <param name="query">What is asked.</param>
    /// <param name="text">A candidate's text.</param>
    /// <returns>The number of shared words.</returns>
    public static int Relevance(string query, string text)
    {
        var words = Words(query);

        return words.Count == 0 ? 0 : Words(text).Count(words.Contains);
    }

    private static HashSet<string> Words(string text)
        => [.. (text ?? string.Empty)
            .Split([' ', '\t', '\r', '\n', ',', '.', '?', '!', ';', ':', '(', ')', '"', '\'', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(word => word.Length >= 4)
            .Select(word => word.ToLowerInvariant())];

    private static object Message(TicketAIMessage message)
        => new
        {
            from = message.FromCustomer ? "Customer" : message.Internal ? "Internal note" : "Agent",
            author = message.Author,
            sent = message.SentUtc.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
            text = message.Text,
        };

    private static object Source(TicketAISource source)
        => new { id = source.Id, kind = source.Kind, title = source.Title, text = source.Text };

    private static List<TicketAISource> Cited(JsonObject value, IReadOnlyList<TicketAISource> sources)
    {
        var ids = AISuggestionGuards.Strings(value, "citations");

        return [.. ids
            .Select(id => (sources ?? []).FirstOrDefault(source => string.Equals(source.Id, id, StringComparison.OrdinalIgnoreCase)))
            .Where(source => source is not null)
            .Distinct()];
    }

    private static JsonArray Citations(IEnumerable<TicketAISource> cited)
        => [.. cited.Select(source => (JsonNode)new JsonObject
        {
            ["id"] = source.Id,
            ["record"] = source.Record.ToString(),
            ["kind"] = source.Kind,
            ["title"] = source.Title,
        })];

    private static TicketAIOption Match(string value, IReadOnlyList<TicketAIOption> options)
        => string.IsNullOrEmpty(value)
            ? null
            : options.FirstOrDefault(option => string.Equals(option.Id, value, StringComparison.OrdinalIgnoreCase))
                ?? options.FirstOrDefault(option => string.Equals(option.Name, value, StringComparison.OrdinalIgnoreCase));
}
