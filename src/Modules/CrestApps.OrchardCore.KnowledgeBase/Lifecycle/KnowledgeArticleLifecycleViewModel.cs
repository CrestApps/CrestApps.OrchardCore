using Microsoft.AspNetCore.Mvc.ModelBinding;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// The lifecycle editor of an article.
/// </summary>
public class KnowledgeArticleLifecycleViewModel
{
    public List<string> Owner { get; set; } = [];

    public DateOnly? ReviewDate { get; set; }

    public bool KnownError { get; set; }

    public string KnownErrorTicketId { get; set; }

    [BindNever]
    public KnowledgeArticleState State { get; set; }

    [BindNever]
    public bool ChangedSinceRequest { get; set; }
}
