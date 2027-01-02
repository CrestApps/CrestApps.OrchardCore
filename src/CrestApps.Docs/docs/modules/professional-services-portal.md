---
sidebar_label: Professional Services Portal
title: Professional Services Portal
description: "The Professional Services Portal module: one client portal at /portal built from registered sections, account-wide request sharing, the approvals of an account's portal administrators, their second sign-in factor and the portal's rate limits."
user_manual: user-manual/service-desk/client-portal
---

The **Professional Services Portal** feature (`CrestApps.OrchardCore.ProfessionalServices.Portal`, module `CrestApps.OrchardCore.ProfessionalServices.Portal`) is the client portal of the Professional Services modules. It depends on Accounts, the Tickets Portal and Orchard Core's Rate Limits, and composes the pages other modules own; it adds no record of its own. Nothing outside the Professional Services modules references it.

## The portal page

`/portal` (route `ProfessionalServicesPortal`, signed-in users) shows the sections a user may open, in order. Every section shows one item of the **account menu** (`UsersConstants.Account.MenuName`, the menu of `/account`): the tile takes the item's title, icon and link, and shows only when the menu has the item for the user, so a page its own module hides (a permission, a feature that is off) has no tile either. The section adds what the page is for, its place on the portal and whether only an account's portal administrators see it (`ProfessionalServicesPortalSection`; `ProfessionalServicesPortalOptions.CreateTiles` matches them).

| Section | Leads to | Who | Account menu item |
| --- | --- | --- | --- |
| **Requests** | `~/account/requests` (Tickets Portal: one's own requests, and the account's for its administrators or when the account shares them) | Everyone | `account-tickets`, from the Tickets Portal |
| **Request a service** | `~/account/requests/new` (the service catalog: ticket types, then categories offered to the account) | Everyone | The portal's, at 40.5 |
| **Help center** | `~/help` (Knowledge Base, when it is on) | Everyone | The portal's, at 45 |
| **Approvals** | `~/portal/approvals` | Portal administrators | The portal's, at 41 |
| **Account members** | `~/account/members` (Accounts: invite people, change their role, remove them) | Portal administrators | `account-members`, from Account Members |
| **Invoices** | `~/my-invoices` (Invoicing: the invoices billed to the account, to read, download and pay) | Portal administrators | `account-invoices`, from Invoicing |
| **Agreements** | `~/account/agreements` (Agreements: the account's agreements and the balance of each entitlement in its current period) | Everyone, with Agreements on | The portal's, at 42 |
| **Projects** | `~/account/projects` (Project Portal: status, dates, milestones and change orders, which administrators approve or reject once no approval request at the provider is pending; decisions are held to 30 per user in ten minutes through Orchard Core's Rate Limits, which the Project Portal turns on) | Everyone, with the Project Portal on | The portal's, at 43 |
| **Estimates** | `~/my-estimates` (Invoicing Estimates: the estimates sent to the account; each opens on its own page to accept or decline) | Portal administrators, with Estimates on | `account-estimates`, from Invoicing |
| **Your account** | `~/account` (Users My Account: the account's overview, with every page the modules add to it) | Everyone | `account-home`, from Users |

## The portal in the account

The portal and the storefront account (`/account`, Users **My account**) are one set of pages with two ways in: the account lists every page the modules add, the portal the ones a client needs. `ProfessionalServicesPortalAccountMenu`, a navigation provider of the account menu, adds **Client portal** (`~/portal`, position 1, id `account-portal`) for signed-in users, and the pages no other module lists there (id `account-portal-{name}`), an administrators' page only when `ProfessionalServicesPortalAccess.GetViewerAsync` says the user administers their account. The portal's **Your account** section leads back to `/account`.

- A page a module already lists in the account menu: `AddProfessionalServicesPortalSection(name, menuItemId, description, position, administratorsOnly, title)`.
- A page only the portal lists: `AddProfessionalServicesPortalPage(name, title, description, icon, url, position, accountMenuPosition, administratorsOnly)`, which adds it to the account menu too.

The Agreements, Projects, Invoices and Estimates sections are registered by the portal's own startups when their feature is on (`[RequireFeatures]`); the pages belong to their modules: `MyAgreementsController` with `AgreementPortalService` (Agreements.Core), `ProjectPortalController` with `ProjectPortalService` (Projects.Core, feature `CrestApps.OrchardCore.Projects.Portal`), and `MyEstimatesController` with `EstimatePortalService` (Invoicing.Core). Each service reads the user's parties through `IPartyMembershipService`: agreements and projects of the accounts the user is a member of, estimates and change-order decisions only for billing access (an account's administrators). A record of another account is not found (404), drafts are never shown, and the portal models carry only what a customer may read: no prices of additions, costs, budget amounts, health comments, team or usage entries.

A portal administrator is an account member with the **Admin** role (`AccountMembersPart`); `ProfessionalServicesPortalAccess.GetViewerAsync` reads it through `IAccountMemberService`. The Professional Services feature sets `AccountMembersOptions.AdministratorRoleName` to **Portal Administrator** (unless the tenant's configuration names another role), so Accounts puts every account admin in that site role and takes them out when no account makes them an admin (see [Accounts](./accounts.md#account-members)).

## Sharing an account's requests

The account's **Client portal** part (`ProfessionalServicesPortalAccountPart.ShareTicketsWithMembers`, added to the Account type by the feature's migration) shares all the account's requests with its members. `ProfessionalServicesPortalTicketSharing` implements `ITicketPortalAccountSharing` (Tickets abstractions), which `TicketPortalAccess` asks for a plain member: such a member's viewer gets `SharedAccountId`, and the Tickets Portal lists and opens the account's requests on desks that serve customers (`TicketPortalViewer.OrganizationAccountId`). Without it, a member sees only their own requests; administrators always see the account's.

## Approvals

A service catalog category or ticket type's approval step can name **The account's administrators** (`TicketApprovalStepDefinition.AccountAdministrators`): `TicketApprovalStarter` adds the administrators of the ticket's account as the step's approvers. `/portal/approvals` lists every one of the account's requests (desks that serve customers, in any status that isn't solved or closed) whose current step waits for the administrator, and the portal page counts the same requests. `ProfessionalServicesPortalAccess.ListApprovalsAsync` reads the account's requests from `ITicketService.ListAsync` a page at a time until all are read, since the ticket index doesn't hold a step's approvers. The page posts the decision to `ITicketService.DecideApprovalAsync` (`POST portal/approvals/{id}`, antiforgery, rate-limit group `professional-services-portal`, 60 a user in ten minutes). A request of another account, or one not waiting for the user, answers 404.

## Security

- **Two-factor sign-in:** the portal adds no rule of its own. Orchard Core's **Settings > Security > User login**, **Two-factor authentication** tab, decides who signs in with a second factor; the Professional Services recipe requires it of the **Portal Administrator** role among others, and every account admin is in that role. There is no per-account setting that requires it of plain members.
- **Scope:** every list and decision is filtered to the user's own account, as the Tickets Portal's lists are; the isolation harness has a probe of the shared account requests.
- **Rate limits:** the Tickets Portal's own limits apply to its pages; the portal's decisions have the `professional-services-portal` group.
