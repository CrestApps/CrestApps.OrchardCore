---
sidebar_label: Article lifecycle
title: Keep Articles Owned, Reviewed and Approved
description: "Give articles an owner and a review date, require approval to publish in some categories, retire old articles, and write an article from a solved ticket."
technical_manual:
  - modules/knowledge-base/lifecycle
---

Articles go out of date. With the article lifecycle, each article has an owner who is reminded to review it, articles in sensitive categories wait for approval before they are published, and old articles are retired rather than deleted.

| | |
| --- | --- |
| **Menu** | The article's editor (**Content** → **Content Items**); the category's term in **Content** → **Taxonomies**; a ticket's page for **Create article** |
| **Permission** | Edit Knowledge Articles; **Manage knowledge article lifecycle** to retire articles from workflows and read the articles data set |
| **Feature** | Knowledge Base Lifecycle; **Approvals** for approval, **Follow-ups** and **Notifications** for reminders, **Tickets** for articles from tickets |

<AskYourAdmin />

## Owner and review date

1. Open the article.
2. In **Owner**, choose who keeps it right.
3. In **Review date**, choose when it should be checked again.
4. Save or publish it.

On the review date, the owner gets a notification, once, unless your administrator changed the days under **Settings** → **Follow-ups**. After the review, set the next review date.

## Approval before publishing

1. Open the category in the Knowledge Base Categories taxonomy and check **Publishing needs approval**. Its sub-categories are governed too.
2. Under **Approvals**, make sure a policy matches the **Knowledge article** type and names the approvers.

When someone publishes an article of a governed category, it isn't published yet: the article is **In review** and an approval is asked. Once approved, the article is published. If it is refused, it goes back to **Draft**.

A recipe or deployment import is different: an article that arrives published in one is published without asking. Only give the right to import recipes and deployment packages to people who may publish governed articles. A file import of content asks for approval as publishing does.

### When the article changes while it is in review

An approval is for the text the approver reviewed. If someone edits the article after approval was asked, the request can't be approved or rejected any more, and the request page and the article's editor say that the article changed.

To ask again:

1. Open the article. On the request page, select **Open the article**.
2. Check the text and select **Publish**. Approval is asked for the text as it is now, and the earlier request is withdrawn.

Who asks again is the new requester. Unless the policy lets requesters approve their own requests, someone else decides.

### When the article no longer needs approval

If the article moves to a category that needs no approval, or its category stops asking for it, publish the article as usual. The request still waiting for it is withdrawn.

## Article states

| State | Meaning |
| --- | --- |
| **Draft** | Being written; readers don't see it |
| **In review** | Waiting for approval to be published |
| **Published** | In the help center |
| **Retired** | Taken out of the help center on purpose; kept for the record |

## Write an article from a ticket

1. Open a solved ticket.
2. In the **Knowledge** card, select **Create article**.
3. A draft opens, with the ticket's subject, the problem as asked and the last answer. You are its owner. Edit it and publish it.

The ticket and the article are linked: the ticket's **Knowledge** card lists the articles that document it. An article written from a problem ticket with incidents is marked as a **Known error** of that ticket.
