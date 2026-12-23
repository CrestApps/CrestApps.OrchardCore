---
sidebar_label: Article lifecycle
title: Article Lifecycle
description: "Knowledge Base Lifecycle: article owners, review dates with a reminder, the Draft, In review, Published and Retired states, approval to publish in governed categories, Create Article from a ticket and known errors."
user_manual: user-manual/knowledge-base/article-lifecycle
---

The **Knowledge Base Lifecycle** feature (`CrestApps.OrchardCore.KnowledgeBase.Lifecycle`, depends on Knowledge Base and Users) gives each article a lifecycle. Its migration adds the **Article Lifecycle** part (`KnowledgeArticleLifecyclePart`) to the Knowledge Article type and the **Category Governance** part (`KnowledgeCategoryGovernancePart`) to the Knowledge Category term type, and creates `KnowledgeArticleLifecycleIndex` (the latest version of each article: state, owner, review date).

| Value | Use |
| --- | --- |
| `OwnerId` | The user who keeps the article right; chosen with the user picker |
| `ReviewDate` | The day the article is due for review |
| `State` | `Draft`, `InReview`, `Published` or `Retired` |
| `KnownError`, `KnownErrorTicketId` | The article describes a known error, of this problem ticket |

## States

`KnowledgeArticleLifecycleHandler` keeps the state with Orchard's publishing: publishing makes an article Published; unpublishing makes it a Draft again, or Retired when it is retired (the **Retire Knowledge Article** workflow task). Orchard's own drafts and versions are unchanged; only published articles are in the help center, its search and suggestions.

## Governed categories

A category whose **Publishing needs approval** is checked (`KnowledgeCategoryGovernancePart.RequiresApproval`) governs its articles and those of the categories under it (`KnowledgeArticleGovernance`). With [Approvals](../approvals.md) on, publishing such an article is cancelled and an approval request of the **Knowledge article** type (`KnowledgeArticle`) is asked about it through `IKnowledgeArticleApprovalGateway`; the article is In review meanwhile and the editor says so. Once the request is approved, the approval type's handler publishes the article's latest version (`KnowledgeArticlePublishGate` lets it through); refused or canceled, it is a Draft again. The policy that decides is the Approvals policy matching the Knowledge article type, as for any approval. Without Approvals, governed articles publish as any other.

## Review reminders

With [Follow-ups](../follow-ups.md) on, the review of an article is a follow-up of the kind **Knowledge article review** (`KnowledgeArticleReview`), counted from midnight of the review date in the site's time zone. By default its owner gets one notice, on the review date; **Settings** → **Follow-ups** changes the days. Without Follow-ups, nobody is reminded.

- **Scheduled on save.** A content handler schedules it when the latest version of a published article has an owner and a review date, whoever saves it: the editor, a recipe, an import, a workflow or an AI tool. Only another date or another owner schedules it again. Clearing the date or the owner, moving the date to the past, unpublishing, retiring or deleting the article cancels it. A date already past schedules nothing.
- **Checked when it is sent.** The handler reads the article again and stops when it is gone, no longer published, or has another review date or owner. After telling the owner it calls `IKnowledgeArticleLifecycleObserver.ReviewDueAsync`, which starts **Knowledge Article Review Due**, also when the owner could not be reached.
- **Articles from before.** The first time Follow-ups is on together with the feature, a background step schedules the reviews still to come of the articles already there, 100 a run. It runs once: a review date changed while Follow-ups or the kind is off gets its follow-up the next time the article is saved with it on.

## Articles from tickets

With [Tickets](../tickets.md) on, the feature registers the record link kind `DocumentedBy` (inverse `Documents`) and adds a **Knowledge** card to a ticket's page: the articles that document the ticket, and **Create article** (`POST Admin/ticket/{id}/knowledge-article`). It needs the right to see the ticket and to edit Knowledge Articles. `KnowledgeArticleDrafts.CreateFromTicketAsync` writes a draft: the ticket's subject as title and summary, its first public message as **Problem** and its last public reply as **Solution**, the agent as owner, and, when the ticket is a problem with incidents, a known error of the ticket. It links the ticket to the article (`DocumentedBy`) and opens the article's editor.

## Workflows, data, recipes and permissions

| Kind | Name |
| --- | --- |
| Workflow events | **Knowledge Article State Changed** (input `ContentItemId`, `Title`, `State`, `Previous`, `OwnerId`); **Knowledge Article Review Due**, with Follow-ups on (input `ContentItemId`, `Title`, `OwnerId`, `ReviewDate`) |
| Workflow task | **Retire Knowledge Article** (`RetireKnowledgeArticleTask`), the article's id as Liquid |
| Data set | `KnowledgeArticles` in the **Knowledge base** data source: state, owner, review date, known error, for readers with **Manage knowledge article lifecycle** |
| Permission | **Manage knowledge article lifecycle** (`ManageKnowledgeArticles`), Administrator and Editor by default |
| Recipes and deployment | The parts are content: articles and categories travel with Orchard's Content steps, with their lifecycle and governance values |
