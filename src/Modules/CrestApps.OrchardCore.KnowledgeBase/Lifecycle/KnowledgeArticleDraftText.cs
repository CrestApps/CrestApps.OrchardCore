namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// The text of a draft article written from a ticket.
/// </summary>
/// <param name="Title">The title.</param>
/// <param name="Summary">The summary.</param>
/// <param name="Body">The body, as Markdown.</param>
public sealed record KnowledgeArticleDraftText(string Title, string Summary, string Body);
