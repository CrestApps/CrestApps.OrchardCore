using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Tickets.Core.AI;

namespace CrestApps.OrchardCore.KnowledgeBase.AI.Suggestions;

/// <summary>
/// Writes a knowledge article from a solved ticket: what the model reads is the public thread only (never internal
/// notes), without the names and e-mail addresses of the people in it or the account's name and e-mail domains, and
/// the draft says when the customer never confirmed the fix.
/// </summary>
public static class KnowledgeArticleComposer
{
    /// <summary>The prompt template.</summary>
    public const string Template = "knowledge-article-from-ticket";

    /// <summary>What replaces a removed name, address or domain.</summary>
    public const string Replacement = "[removed]";

    /// <summary>
    /// The terms an article never contains: the people of the thread, their e-mail addresses, and the account's name and
    /// e-mail domains.
    /// </summary>
    /// <param name="thread">The public thread.</param>
    /// <param name="requesterName">The requester's name.</param>
    /// <param name="accountName">The account's name.</param>
    /// <param name="accountDomains">The account's e-mail domains.</param>
    /// <returns>The terms, the longest first.</returns>
    public static IReadOnlyList<string> RemovedTerms(IEnumerable<TicketAIMessage> thread, string requesterName, string accountName, IEnumerable<string> accountDomains)
    {
        var messages = (thread ?? []).ToList();
        var terms = new List<string>(TicketAIComposer.PersonalTerms(messages, requesterName));

        // Agents' names stay out too: an article speaks for the team.
        terms.AddRange(messages.Where(message => !string.IsNullOrWhiteSpace(message.Author)).Select(message => message.Author.Trim()));

        if (!string.IsNullOrWhiteSpace(accountName))
        {
            terms.Add(accountName.Trim());
        }

        terms.AddRange((accountDomains ?? []).Where(domain => !string.IsNullOrWhiteSpace(domain)).Select(domain => domain.Trim()));

        return [.. terms.Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(term => term.Length)];
    }

    /// <summary>
    /// Whether the customer confirmed the fix: they wrote after the team's last public reply.
    /// </summary>
    /// <param name="thread">The public thread, oldest first.</param>
    /// <returns><see langword="true"/> when they did.</returns>
    public static bool CustomerConfirmed(IReadOnlyList<TicketAIMessage> thread)
    {
        var lastTeam = -1;
        var lastCustomer = -1;

        for (var index = 0; index < thread.Count; index++)
        {
            if (thread[index].FromCustomer)
            {
                lastCustomer = index;
            }
            else
            {
                lastTeam = index;
            }
        }

        return lastTeam >= 0 && lastCustomer > lastTeam;
    }

    /// <summary>
    /// Writes the input: the subject and the public messages, by role, with the removed terms taken out.
    /// </summary>
    /// <param name="subject">The ticket's subject.</param>
    /// <param name="thread">The thread, oldest first; internal notes are left out here.</param>
    /// <param name="removedTerms">The terms to take out.</param>
    /// <returns>The input.</returns>
    public static string Input(string subject, IEnumerable<TicketAIMessage> thread, IReadOnlyList<string> removedTerms)
    {
        var messages = (thread ?? []).Where(message => !message.Internal && !string.IsNullOrWhiteSpace(message.Text)).ToList();

        string Clean(string text)
            => AISuggestionGuards.RemoveTerms(text ?? string.Empty, removedTerms, Replacement);

        return AISuggestionGuards.ToInput(new
        {
            subject = Clean(subject),
            customerConfirmed = CustomerConfirmed(messages),
            thread = messages.Select(message => new { from = message.FromCustomer ? "Customer" : "Support", text = Clean(message.Text) }),
        });
    }

    /// <summary>
    /// Reads the draft: title, summary, symptom, cause and fix, as a Markdown body.
    /// </summary>
    /// <param name="answer">The model's answer.</param>
    /// <param name="customerConfirmed">Whether the customer confirmed the fix.</param>
    /// <param name="unconfirmedNote">The note a draft carries when the customer never confirmed the fix.</param>
    /// <param name="unreadable">The error when the answer has no article.</param>
    /// <returns>The reading.</returns>
    public static AISuggestionReading Read(string answer, bool customerConfirmed, string unconfirmedNote, string unreadable)
    {
        if (AISuggestionGuards.ReadJsonObject(answer) is not { } value
            || AISuggestionGuards.String(value, "title") is not { Length: > 0 } title
            || AISuggestionGuards.String(value, "solution") is not { Length: > 0 } solution)
        {
            return new AISuggestionReading { Error = unreadable };
        }

        var summary = AISuggestionGuards.String(value, "summary") ?? title;
        var problem = AISuggestionGuards.String(value, "problem");
        var cause = AISuggestionGuards.String(value, "cause");
        var body = new StringBuilder();

        if (!string.IsNullOrEmpty(problem))
        {
            body.AppendLine("## Problem").AppendLine().AppendLine(problem).AppendLine();
        }

        if (!string.IsNullOrEmpty(cause))
        {
            body.AppendLine("## Cause").AppendLine().AppendLine(cause).AppendLine();
        }

        body.AppendLine("## Solution").AppendLine().AppendLine(solution);

        // A fix nobody confirmed is said so, whatever the model wrote.
        if (!customerConfirmed && !solution.Contains("not confirmed", StringComparison.OrdinalIgnoreCase))
        {
            body.AppendLine().AppendLine("> " + unconfirmedNote);
        }

        var markdown = body.ToString().Trim();

        return new AISuggestionReading
        {
            Text = markdown,
            Result = new JsonObject
            {
                ["title"] = title.Length > 200 ? title[..200] : title,
                ["summary"] = summary,
                ["body"] = markdown,
                ["customerConfirmed"] = customerConfirmed,
                ["status"] = "Draft",
                ["articleId"] = null,
            },
        };
    }
}
