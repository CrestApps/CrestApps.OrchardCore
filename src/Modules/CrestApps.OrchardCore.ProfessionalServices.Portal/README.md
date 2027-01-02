# Professional Services Portal

The client portal of the Professional Services modules: one page at `/portal`, account-wide request sharing, the approvals of portal
administrators and their second sign-in factor. Each tile of the page shows an item of the account menu (`/account`),
with that item's title, icon and link: an item another module adds (requests, account members, invoices, estimates;
`AddProfessionalServicesPortalSection`), or a page only the portal adds to the menu (request a service, help center, approvals,
agreements, projects; `AddProfessionalServicesPortalPage`). A **Client Portal** item in the menu and the portal's **Your Account** tile
lead from one to the other.

- Feature: `CrestApps.OrchardCore.ProfessionalServices.Portal` (depends on Accounts, the Tickets Portal and Rate Limits).
- Technical manual: `src/CrestApps.Docs/docs/modules/professional-services-portal.md`.
- User manual: `src/CrestApps.Docs/docs/user-manual/service-desk/client-portal.md`.