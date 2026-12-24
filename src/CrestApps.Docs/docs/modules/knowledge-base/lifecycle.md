---
sidebar_label: Article lifecycle
title: Article Lifecycle
description: "Knowledge Base Lifecycle: article owners, review dates with one reminder, the Draft, In review, Published and Retired states, approval to publish in governed categories, Create Article from a ticket and known errors."
user_manual: user-manual/knowledge-base/article-lifecycle
---

The **Knowledge Base Lifecycle** feature (`CrestApps.OrchardCore.KnowledgeBase.Lifecycle`, depends on Knowledge Base and Users) gives each article a lifecycle. Its migration adds the **Article Lifecycle** part (`KnowledgeArticleLifecyclePart`) to the Knowledge Article type and the **Category Governance** part (`KnowledgeCategoryGovernancePart`) to the Knowledge Category term type, and creates `KnowledgeArticleLifecycleIndex` (the latest version of each article: state, owner, review date, whether a reminder is due).

| Value | Use |
| --- | --- |
| `OwnerId` | The user who keeps the article right; chosen with the user picker |
| `ReviewDate`, `ReviewReminderSentFor` | The day the article is due for review, and the review date its owner was reminded of |
| `State` | `Draft`, `InReview`, `Published` or `Retired` |
| `KnownError`, `KnownErrorTicketId` | The article describes a known error, of this problem ticket |

## States

`KnowledgeArticleLifecycleHandler` keeps the state with Orchard's publishing: publishing makes an article Published; unpublishing makes it a Draft again, or Retired when it is retired (the **Retire Knowledge Article** workflow task). Orchard's own drafts and versions are unchanged; only published articles are in the help center, its search and suggestions.

## Governed categories

A category whose **Publishing needs approval** is checked (`KnowledgeCategoryGovernancePart.RequiresApproval`) governs its articles and those of the categories under it (`KnowledgeArticleGovernance`). With [Approvals](../approvals.md) on, publishing such an article is cancelled and an approval request of the **Knowledge article** type (`KnowledgeArticle`) is asked about it through `IKnowledgeArticleApprovalGateway`; the article is In review meanwhile and the editor says so. Once the request is approved, the approval type's handler publishes the article's latest version (`KnowledgeArticlePublishGate` lets it through); refused or canceled, it is a Draft again. The policy that decides is the Approvals policy matching the Knowledge article type, as for any approval. Without Approvals, governed articles publish as any other.

## Review reminders

The **Remind knowledge article reviews** background task (hourly, with `BackgroundTaskTelemetry`) runs `KnowledgeArticleReviewReminders.SendDueAsync`: each published article whose review date is today (in the site's time zone) or before and whose owner wasn't reminded of that date gets `ReviewReminderSentFor` set first, then its owner is told through `IKnowledgeArticleReviewNotifier` (Orchard's notifications, with Notifications on). A reminder is sent once per review date; setting a new review date starts the next one.

## Articles from tickets

With [Tickets](../tickets.md) on, the feature registers the record link kind `DocumentedBy` (inverse `Documents`) and adds a **Knowledge** card to a ticket's page: the articles that document the ticket, and **Create article** (`POST Admin/ticket/{id}/knowledge-article`). It needs the right to see the ticket and to edit Knowledge Articles. `KnowledgeArticleDrafts.CreateFromTicketAsync` writes a draft: the ticket's subject as title and summary, its first public message as **Problem** and its last public reply as **Solution**, the agent as owner, and, when the ticket is a problem with incidents, a known error of the ticket. It links the ticket to the article (`DocumentedBy`) and opens the article's editor.

## Workflows, data, recipes and permissions

| Kind | Name |
| --- | --- |
| Workflow events | **Knowledge Article State Changed** (input `ContentItemId`, `Title`, `State`, `Previous`, `OwnerId`); **Knowledge Article Review Due** (input `ContentItemId`, `Title`, `OwnerId`, `ReviewDate`) |
| Workflow task | **Retire Knowledge Article** (`RetireKnowledgeArticleTask`), the article's id as Liquid |
| Data set | `KnowledgeArticles` in the **Knowledge base** data source: state, owner, review date, known error, for readers with **Manage knowledge article lifecycle** |
| Permission | **Manage knowledge article lifecycle** (`ManageKnowledgeArticles`), Administrator and Editor by default |
| Recipes and deployment | The parts are content: articles and categories travel with Orchard's Content steps, with their lifecycle and governance values |
