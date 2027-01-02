---
sidebar_label: Client portal
title: Give Customers a Client Portal
description: "One portal page for your customers: their requests, the service catalog, the help center, and approvals and people for each account's portal administrators."
technical_manual:
  - modules/professional-services-portal
---

The client portal is one page, `/portal`, where your customers find everything: their requests, the service catalog, the help center and, for the people who administer their account, the requests waiting for their approval and their colleagues' access.

| | |
| --- | --- |
| **Menu** | Customers open `/portal`; set an account up on its page under **Accounts** |
| **Permission** | Customers sign in; an account's portal administrators are its members with the **Admin** role |
| **Feature** | Professional Services Portal (it brings Accounts and the Tickets Portal); **Knowledge base** for the help center |

<AskYourAdmin />

## What customers see

- **Requests**: their requests, with the conversation, replies and files.
- **Request a service**: the service catalog, a kind of request then a category, with the categories offered to their account and their prices.
- **Help center**: the help articles, with the Knowledge Base on.
- **Agreements**: their account's agreements and what is left of each allowance (hours, money or incidents) this period, with Agreements on.
- **Projects**: their account's projects, with their status, dates, milestones and change orders, with the Project Portal on.

A portal administrator also sees:

- **Approvals**: every request of the account waiting for their approval, newest first, to approve or refuse with a comment. The portal page says how many there are.
- **Account members**: the account's portal users, to invite, make an admin or a member, or remove. The account always keeps one admin: make someone else an admin before the last one steps down or leaves.
- **Invoices**: the account's invoices, to read, download and pay.
- **Estimates**: the estimates (quotes) sent to the account, each opening on its page to accept or decline, with Estimates on.
- On a project, the **Approve** and **Reject** buttons of a change order waiting for approval. The decision is final: an approved change order is added to the project's budget at once. While your own approvers still review it, the customer sees **Waiting for review** instead of the buttons.

Customers never see your prices on agreements, your costs, a project's budget or a change order's amount, or anything of another account.

## The portal and the customer's account

The portal and the customer's account (**Account** in the user menu, `/account`) lead to the same pages. The portal's last tile, **Your account**, opens the account, with the customer's notifications and invoices. The account's menu starts with **Client portal**, which opens the portal, and lists **Request a service**, **Help center**, **Agreements** and **Projects** next to **Requests**, **Invoices** and **Estimates**; a portal administrator also finds **Approvals** there. A page has the same name in both places.

In the user menu on your site's pages, **Profile** opens a person's profile in the admin, so it shows only to people who may open the admin. A customer uses **Account** instead.

## Set up an account

1. Open the account under **Accounts**.
2. Give the people who run the account's portal the **Admin** role: on each person's user page, pick the account on the **Account membership** card and choose **Admin**, or invite them as an admin. An admin can then make others admins from **Account members** in the portal. Every admin is put in the **Portal Administrator** role, so they must sign in with a second factor and are asked to set one up when they next sign in; a person who stops being an admin leaves the role.
3. Check **Members see all the account's requests in the portal** if everyone at the account should follow all its requests. Otherwise each member sees only their own, and the administrators see all of them.
4. Save the account.

## Let customers approve their own requests

In a catalog category's **Approval** (see [service catalog](service-catalog.md)), check **The account's administrators** on a step. A request of that category waits for one of the requester's account administrators, who decides it under **Approvals** in the portal.
