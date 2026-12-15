# PSA Portal

The client portal of the PSA: one page at `/portal` built from registered sections (my requests, request a service, the
help center, and approvals and people for an account's portal administrators), account-wide request sharing, the
approvals of portal administrators and their second sign-in factor. The portal's sections that no other module adds
to the account menu (help center, approvals, agreements, projects, quotes) are added to it with a **Client Portal**
item, and the portal's **Your Account** section leads to `/account`, so the portal and the account link to each other.

- Feature: `CrestApps.OrchardCore.Psa.Portal` (depends on Accounts, the Tickets Portal and Rate Limits).
- Technical manual: `src/CrestApps.Docs/docs/modules/psa-portal.md`.
- User manual: `src/CrestApps.Docs/docs/user-manual/service-desk/client-portal.md`.