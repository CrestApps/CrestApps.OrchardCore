---
sidebar_label: Tenant Hierarchy
title: Tenant Hierarchy
description: Parent tenants that create, manage and enter their own child tenants, with strict isolation between tenants and full attribution of every action.
user_manual:
  - user-manual/administration/child-tenants
  - user-manual/administration/tenant-hierarchy
---

The Tenant Hierarchy module lets a tenant that the platform marks as a **parent** create and manage its own **child** tenants, and lets the parent's users open a child tenant without signing in again. The motivating case is a bookkeeping firm (the parent) that runs one site per client business (the children). The Default tenant stays the platform root and still manages every tenant through the standard Tenants admin.

This video walks through the problem the module solves, each screen, and how it keeps tenants isolated. The [setup](#install-the-host-guards) and [security](#isolation-between-parents) parts are also below as short screencasts, and the [User Manual](../user-manual/administration/child-tenants.md) has one for each task.

<YouTube video="tenant-hierarchy" title="Video overview of the Tenant Hierarchy: making a parent, adding and opening clients, managing them, access rules, activity and security" />

| Feature name | Feature ID | Where it runs |
| --- | --- | --- |
| Tenant Hierarchy Platform | `CrestApps.OrchardCore.TenantHierarchy.Platform` | The Default tenant only. Makes tenants parents, edits their policies and shows the whole hierarchy. |
| Parent Tenant | `CrestApps.OrchardCore.TenantHierarchy.Parent` | A parent tenant. Forced on when the platform makes the tenant a parent. |
| Child Tenant | `CrestApps.OrchardCore.TenantHierarchy.Child` | Every child tenant. Forced on after the child is set up. |

The Parent and Child features never depend on the Platform feature or on `OrchardCore.Tenants`: a feature that depends on a Default-only feature is unavailable in every other tenant. The Parent feature depends on `CrestApps.OrchardCore.Users` for the user picker of the access rules.

How people use the screens is described in the User Manual: [Child tenants](../user-manual/administration/child-tenants.md) for a parent's users and [Tenant hierarchy](../user-manual/administration/tenant-hierarchy.md) for platform administrators.

## Install the host guards

<YouTube video="tenant-hierarchy" title="Video of setting up the tenant hierarchy: AddTenantHierarchy in Program.cs, the TenantHierarchy section of appsettings.json, and a provisioner for another database server" start={477} end={520} />

The module needs host-level services that run in every tenant: the scope guard, the feature guard, the egress guard, the cookie hardening, the parent removal guard, the Fetch Metadata guard and the pages for addresses that are not available. Register them in `Program.cs`:

```csharp
builder.Services
    .AddOrchardCms(orchardCore => orchardCore
        .AddTenantHierarchy());
```

Each guard reads the tenant's own shell settings and does nothing for a tenant that is not a parent or a child. Until `AddTenantHierarchy()` is called, the platform refuses to make parents and a parent refuses to create children, and both screens show a warning.

## How it works

### Where the facts live

| Fact | Store | Who changes it |
| --- | --- | --- |
| `TenantHierarchy:Role` (`Parent` or `Child`), the parent policy `TenantHierarchy:Policy:*`, a child's `TenantHierarchy:ParentTenantId` | Shell settings | The platform, and the module's own code. Tenant administrators cannot edit shell settings. |
| The registry of child tenants, access grants, one-time codes, delegated access sessions, favorites | The parent's database, collection `TenantHierarchy` | The parent's administrators, through the screens |
| The activity of the child tenants | The parent's Orchard Core audit trail, category `TenantHierarchy` | The module only |
| User links (which local user belongs to which parent user) | The child's database, collection `TenantHierarchy` | The module only |

A child is named by an opaque tenant name such as `u_7k2m9q4x1c`; its display name goes into the tenant `Description`, and the parent's display name into `Category`, so the Default tenant's Tenants admin can filter by parent.

### The broker and the scope guard

`ITenantHierarchyBroker` is the only code path from one tenant of a hierarchy to another. The caller is the tenant whose code is running, identified by its own `ShellSettings`; the other side is resolved from host-controlled settings only, and the link must hold in both directions: the parent's registry names the child, and the child's settings name the parent. Requests carry the identifier of an entry in the parent's own registry, never a tenant name, so an identifier from another parent simply does not exist.

`AddTenantHierarchy()` replaces the host's `IShellHost` with `GuardedShellHost`, a decorator that checks every call against the tenant whose code is running:

| Code running in | May reach |
| --- | --- |
| No tenant, or the Default tenant | Every tenant |
| An ordinary tenant | Any tenant that is not a parent or a child |
| A parent | Itself; reads of its own children; changes and scopes on one of its children only inside a broker call for that child |
| A child | Itself; its own parent only inside a broker call for that parent |

Every tenant may also reach the Default tenant, because Orchard Core itself reads Default's settings and opens its scope for feature profiles and for the removal lock. Calls that change a tenant or open its scope throw `TenantHierarchyAccessDeniedException` and log both tenant names; `GetAllSettings`, `ListShellContexts`, `TryGetSettings` and `TryGetShellContext` hide what is out of reach. The guard covers every installed feature. It does not stop malicious server code: all tenants run in one process, so only install modules you trust.

### Delegated access

Opening a child follows the shape of the OAuth 2.0 authorization code flow with PKCE. The code is redeemed in process through the broker instead of over HTTP, and the child is authenticated by its own shell settings instead of a secret.

```mermaid
sequenceDiagram
    autonumber
    participant B as Browser
    participant P as Parent (firm.platform.com)
    participant C as Child (biz1.firm.platform.com)
    B->>P: GET /delegated-access/open/{entryId}
    P->>P: Check "Enter child tenants" and an access grant
    P-->>B: 302 to C /delegated-access/enter
    C->>C: State and PKCE verifier in an encrypted cookie
    C-->>B: 302 to P /delegated-access/authorize
    P->>P: Check the child, the grant and the MFA policy; store a hashed one-time code (60 s)
    P-->>B: 302 to the callback address from the child's settings
    B->>C: GET /delegated-access/callback
    C->>P: Broker RedeemCodeAsync(code, verifier)
    C->>C: Find or create the linked user, sync its roles, sign in
```

- The code has 256 random bits, is stored as a SHA-256 hash, is valid for 60 seconds and is burned by the first attempt, even a failed one. Redemption saves the code with a concurrency check, so of two racing redemptions only one succeeds.
- The callback address is built from the child's shell settings, never from the request, and `returnUrl` must be local.
- `/delegated-access/open`, `/authorize`, `/enter` and `/callback` answer only navigations: a request whose `Sec-Fetch-Mode` is not `navigate` is refused. Responses send `Cache-Control: no-store` and `Referrer-Policy: no-referrer`.
- Unknown children, children of another parent and missing grants all give the same error page.

### Linked users

On first entry the child creates a local **linked user** for the parent user, named `{parent user name}+{parent slug}` (for example `alice+firma`), with no password and the parent user's email when no local user uses it, otherwise an address under `.invalid`. Links are matched by parent tenant and parent user, never by name or email, and an old link is kept when its local user is deleted. The linked user gets exactly the child roles its grants give; every other role is removed, because roles come from the parent only.

A child administrator cannot act as a linked user:

| Attempt | Block |
| --- | --- |
| Sign in with a password, even one written by the Users recipe step | `ILoginFormEvent` refuses password and external logins for linked users; the check reads the module's own collection |
| Edit, delete or assign roles to a linked user in the admin | An authorization handler fails `ManageUsers`, `EditUsers`, `DeleteUsers`, `AssignRoleToUsers` and their per-role variants when the resource is a linked user. A failure wins over the handler that gives administrators every permission. |
| Give the linked user a password | An `IUserEventHandler` removes any password hash when the user is saved, and every entry removes it again |
| Lock the parent user out by disabling the linked user | The next entry enables it again |

### Sessions

The child validates a delegated session with the parent at the policy's interval, from the application cookie's `OnValidatePrincipal` event. A session ends when it is idle too long, older than its lifetime, its parent user is disabled or changed their security stamp, no grant covers the child any more, the child is no longer ready, the user leaves the child, the parent user signs out of the parent (each parent sign-in carries its own identifier), or the user chooses **Sign out of every child tenant**. A linked user that has no delegated session claims is signed out on its next request.

### The tenant switcher

In a child, users who entered through delegated access see a switcher in the admin navbar with the parent's name, a link back to the parent and a **Switch** link. The list of other children is always served by the parent: the hosted mode links to the parent's picker page, and the embedded mode frames the parent's picker, which is served with `frame-ancestors` set to that child only. The child's page never contains another child's name or address.

### Child tenant life cycle

Creating a child validates the slug (a DNS label of 3 to 40 lowercase letters, digits and inner hyphens, not reserved), checks the quota under a distributed lock, builds the host from the parent policy, places the database through a provisioner, writes the shell settings and the registry entry, and runs the setup after the request with a bootstrap administrator whose password is never stored and which is disabled right after setup. The Child feature is forced on through the tenant's `Features` configuration after setup succeeds.

Suspending disables the tenant, resuming enables it, and removing calls Orchard Core's `IShellRemovalManager` and then the provisioner. A parent's policy can keep a removed child suspended and restorable for a number of days; the **Tenant hierarchy maintenance** background task removes it when the period ends and deletes expired codes. A child that the platform turned on again during that time is not removed: the list says so, the audit trail records it once, and the removal is carried out only after the child is offline again.

A parent that still has children cannot be removed, not even from the Default tenant's Tenants admin: the guard is registered as a tenant-level removing handler, which runs before the handlers that drop the tables, and as a host-level handler for an uninitialized parent.

Everything that changes one child, from its setup to its removal, waits for the same distributed lock, then reads the registry entry and the stored state of the tenant again before it decides. A person waits a few seconds, and is then told that the child is busy. An automation waits for as long as a setup normally takes. A child that is being removed cannot be resumed.

A setup error is stored on the registry entry, and an error of the hierarchy is logged, without the child's connection string, its credentials or the bootstrap password. The migration of this version cleans the errors stored earlier. Audit trail events written earlier are not rewritten.

#### When the application stops half way

| It stopped | What happens next |
| --- | --- |
| Before the child's tenant was written | A repeated request from a workflow cleans up and creates the child again. |
| After the tenant was written, before the registry entry knew which one it is | The entry finds its tenant by the parent and the entry id in the tenant's settings, and continues with it. |
| During the setup, before the tenant started | The child shows **Setup failed**, so a person or a workflow can retry it. |
| After the tenant started, before the setup was finished | The setup is finished: the bootstrap account is turned off, and the child becomes ready. A tenant that was suspended meanwhile becomes ready too and stays suspended; its bootstrap account is turned off once it runs, also when the platform turns it on. |
| During a removal | The removal is carried out. When the platform has moved the tenant or made it an ordinary one, only the registry entry is deleted. When the platform has turned the site on again, the removal ends and the child can be changed again. |

The **Tenant hierarchy maintenance** background task does this for a child nobody asks for again, 15 minutes after it was created. A retry of a failed setup checks the limit, the recipe, the address and the new database first, and only then removes the failed child. The task handles each child on its own, so one that cannot be removed or finished is logged and tried again, and does not hold up the others.

**Retry**, **Discard** and a repeated **Create Child Tenant** task never remove a site that exists. The parent and `ITenantHierarchyBroker` both read the stored state of the tenant right before a removal, and refuse one that is running or suspended. A child that shows **Setup failed** although its site exists is put right by suspending and resuming it, which finishes the setup, or is suspended and then removed like any other child.

The registry entry records that the bootstrap account may be on (`IsSetupAccountOpen`) before the site first runs, and again before an unfinished site is resumed. A site that runs with that mark is unfinished, whatever its status: the maintenance task, and every change except a suspension, turns the account off first.

An entry saved before this version has no mark, which does not prove that its bootstrap account is off: when that failed during the setup, it was only logged, and the child became ready all the same. The password of the account was random and never stored. To check a child made before this version:

1. Open the child tenant and go to **Access control** → **Users**.
2. Search for `hierarchy-bootstrap-`.
3. When the account is enabled, select it and choose the bulk action **Disable**.

A running site whose setup was not finished can be suspended. Any other change finishes the setup first, and fails with the reason when that is not possible. The first start of a tenant can take longer than the 30 seconds the parent waits for it: the setup then ends as busy, not as failed, and a repeat or the maintenance task finishes it.

#### Who suspended a child

The registry entry keeps who suspended a child, when and why (`Suspension`), and the list shows it. It also keeps whether that was a person or an automation, such as a workflow, because an automation resumes only what an automation suspended. A person can take a workflow's suspension over with **Manage** → **Keep suspended**: from then on only a person resumes the child.

Removing a child, and restoring one whose removal was scheduled, takes the suspension over in the same way: the child stays suspended until a person resumes it, also when the removal fails.

A child without that record counts as suspended by a person. That is one that was suspended before this version, by the platform, or before the platform moved it to another parent. The record also names the version of the tenant's settings it was made with (`SettingsVersionId`) and counts only for that version. When a platform administrator turns the child on in the Tenants admin and off again, the record no longer counts, so a workflow does not resume it. Changes the parent makes to a suspended child, and changes of the parent's policy, keep the record valid.

### The owner of a child

A child can belong to one record of the parent tenant, such as a customer, an account or a contract. The registry entry keeps it in `Owner`, a `RecordRef` (`Kind:Id`, for example `Content:4tav...` for a content item), so the module knows no other module. The kind compares without case, and is stored the way its module spells it. Any kind that a module registers with `AddRecordSource<T>` can be an owner, and a kind that no enabled module registers is kept as it is. A record can own several children.

- The list and the edit screen of the child name the owner and link to it, but only for a user who may see that record: `IRecordSource.CanViewAsync` decides. Everybody else sees **Owner not available**.
- The admin page of a content item shows its children to users with `ViewChildTenants`, in the **Service** tab of an account and in a card on other content items. Another module shows the same list on the page of its own record with the view component, by name: `@await Component.InvokeAsync("OwnerChildTenants", new { kind = "Order", id = Model.OrderId })`. It shows nothing outside a parent tenant, for a user who may not view child tenants, or when the record owns none.
- The edit screen changes the owner, and lets a user pick only records they may see. The change is recorded in the audit trail as an edit.
- Moving a child to another parent drops its owner, because the record belongs to the old parent.

### The plan of a child

A child can have a plan, a `ChildTenantPlan`: its name, the feature profile that says which features it may turn on, its limits by kind, and dated exceptions to those limits. A child without a plan has no limits of its own. Nothing here knows what a limit counts; the module that owns a kind reads it.

- The plan is written into the child's shell settings by the parent, under `TenantHierarchy:Plan`, with the profile in `FeatureProfile`. The child can read it with `ShellSettings.GetChildTenantPlan()`, and has no screen, recipe step or API that changes it.
- The feature profiles are those of Orchard Core (`OrchardCore.Tenants.FeatureProfiles`) in the Default tenant. A parent may use only the ones its policy lists, and a profile that doesn't exist is refused, because Orchard Core allows every feature for a profile it doesn't know.
- A smaller plan never turns a feature off. The child's **Features** page marks the ones that are on and no longer in the plan, and the parent can turn them off.
- `ManagedBy` names the module that decides the plan, such as the one that sold the site. The edit screen then shows the plan and doesn't change it.

### The limits of a child

**Manage** → **Limits** in the list of children opens the limits of one child: what the child uses now, its limits, and the limits that are higher for a while.

- A limit is a whole number of a kind, such as `Staff`. The module that counts the kind names it. See [the kinds of limit](site-limits.md#the-kinds-of-limit).
- What is used is read from the running child through the broker (`ITenantHierarchyBroker.GetChildUsageAsync`). A child that is suspended or doesn't answer shows its limits without what is used.
- **Raise a limit** adds a dated exception with a reason. It must be higher than the plan's limit, and applies through its last day in the child's time zone. **End now** takes it away.
- The limits of a plan that another module decides (`ManagedBy`) can't be changed here. They can be raised for a while, and the exceptions stay when that module writes the plan again.
- A child with a plan always has the [Site Limits](site-limits.md) feature on, so its administrators can't turn the limits off.
- Every change is in the audit trail of the parent.

### A second place for a child

A child can be moved to another database and folder, which is how [Site Backups](site-backups.md) restores one. The broker does it in steps, and a caller fills the new place in between:

- `CreateChildPlaceAsync` makes an empty database and a folder (`App_Data/SitePlaces/{tenant}/{place}`) beside those the child uses. The registry entry keeps it in `Replacements`.
- `SwitchChildAsync` stops the child, lets running requests end, exchanges the folders, points the settings at the new database and starts the child. When it fails, everything is put back. When the application stops in between, calling it again finishes it. What the child had before is kept as a place of its own.
- `RemoveChildPlaceAsync` removes a place the child doesn't use. Removing the child removes its places too.

A child that was switched with a **restore point** runs no background tasks, because it would repeat what it did after that moment. `ReleaseChildWorkAsync` runs every `IRestoredSiteHandler` of the child and then turns them on again. A module reads the restore point with `ShellSettings.GetRestorePointUtc()`.

### The administrator of a child

The people of a site need an administrator of their own. The parent invites one by e-mail from **Manage** → **Site administrator**, and never learns a password:

1. The broker makes a local user with the Administrator role in the child, without a password, and keeps only the hash of a random secret, for 7 days.
2. The parent sends the link through `ITemplatedEmailSender`, with the kind `child-tenant-administrator-invitation`, which a site can write a template for. The link is in that e-mail only. It is never saved, logged, shown to the parent or written to the audit trail.
3. The person opens `/site-administrator/{token}` in the child, chooses a password and is signed in. Opening the page uses nothing up, because mail programs open links too. The link then no longer works.

A new invitation ends the earlier one, and may go to another address until the person accepts. After that, the people of the site manage its accounts. With **Rate Limits** on in the child, the page takes 30 requests a minute from one network.

### Feature guard

| Feature | Rule |
| --- | --- |
| Parent Tenant | Available only in a parent |
| Child Tenant | Never offered; forced on through configuration |
| Tenant Hierarchy Platform | Default only |
| `OrchardCore.OpenId.Validation` | Blocked in parents and children |
| `OrchardCore.Deployment.Remote` | Blocked in children |
| `OrchardCore.Queries.Sql` | Blocked in children that share a database (schema or table prefix strategies) |
| The policy's blocked features | Blocked in that parent's children |

A validation provider only filters what can be enabled; it does not switch off a feature that is already on. The platform's parent screen lists any blocked feature found enabled in a child. Setup recipes are filtered too: a recipe step that asks for a blocked feature is ignored.

### Egress guard and cookies

In parent and child tenants, every `HttpClient` from `IHttpClientFactory` refuses requests to the hosts of the application's own tenants and to loopback, link-local, private and shared addresses. The host check runs before any DNS lookup; the address check runs on the address the connection actually opens to, so DNS rebinding cannot get around it. Requests through a proxy are checked by destination.

The authentication and antiforgery cookies of parent and child tenants get the `__Host-` prefix, `Path=/`, no domain and `Secure`, so a child's script cannot plant a cookie for its parent or a sibling. A parent also refuses every request a child page makes with a script (`Sec-Fetch-Site: same-site` and a mode other than `navigate`).

### Activity in the audit trail

The Parent feature depends on `OrchardCore.AuditTrail` and records every life-cycle, access and session event in the parent's audit trail, in the `TenantHierarchy` category, with the child's registry entry as the correlation identifier. The **Activity** menu item opens `/Admin/AuditTrail?q=category:TenantHierarchy`, and a child's **Manage** → **Activity** opens `/Admin/AuditTrail/{entryId}`. Each event stores a `HierarchyAuditEvent` with the child, the user, the session reference, the authentication methods, the client address and details, which `HierarchyAuditTrailEventDisplayDriver` shows in the list and on the event page. Events can be turned off and are trimmed like any other audit trail event, under **Settings** → **Audit trail**. Events are only written in the parent: a child's own users never see them.

### Unavailable addresses

A tenant that is suspended or not set up yet serves no pages. Orchard Core answers its address with nothing, or, when the Default tenant has no host name, with the platform site and its sign-in page. So the host answers the addresses of a hierarchy itself (`UnavailableAddressMiddleware`), ahead of every tenant:

| The tenant of the address | What its visitors read | Status |
| --- | --- | --- |
| Suspended | **This site is not available right now** | `503` |
| Suspended with **It is down for maintenance** | **This site is down for maintenance** | `503` |
| Not set up yet | **This site is being set up**; the page loads again by itself | `503` |
| Removed, or never there under a parent's host | **This site is not available** | `404` |

It matches the hosts of every parent and child tenant, with or without a port, and every host under a parent's host. A host of an ordinary tenant, and one nobody has, are left alone. The pages follow the reader's light or dark setting, are in the language they prefer of the ones the Default tenant supports, and are never cached or indexed. They never say why a site is suspended.

The page of a suspended child asks **Do you run this site?** and links to `/site-owner/{entryId}` in its parent. After signing in, the person the child belongs to is sent to what brings it back, such as the payment that is overdue, or is told to contact the parent when a person suspended it. Everybody else reads only that the site doesn't belong to their account. A module that gives its records child tenants says who that person is, and which page they need, with an `IChildTenantOwnerPageProvider`:

```csharp
services.AddScoped<IChildTenantOwnerPageProvider, SubscriptionSiteOwnerPageProvider>();
```

`FindAsync(owner, user)` returns `null` for a record of another module or of another user. [Subscriptions](subscriptions.md#selling-child-tenants-from-a-parent-tenant) registers one for the sites it sells.

## Isolation between parents

One parent never reaches another parent or the other parent's children, and their children never reach each other. Each door between two hierarchies has its own block, and most have two, so one mistake does not open it.

<YouTube video="tenant-hierarchy" title="Video of how the tenant hierarchy stays secure: the one-time code with PKCE, linked accounts, the guards between tenants, and cookies and addresses" start={424} end={478} />

| Door | What blocks it |
| --- | --- |
| Code in a parent calls `IShellHost` for another hierarchy | `GuardedShellHost` hides the other parent and its children from `GetAllSettings` and `TryGetSettings`, and `GetScopeAsync`, `UpdateShellSettingsAsync`, `ReloadShellContextAsync` and `RemoveShellSettingsAsync` throw `TenantHierarchyAccessDeniedException`, inside a broker call or not. A settings object crafted to name the caller as parent is checked against the host's own copy. |
| The parent's broker or services get another parent's identifier | The registry, the access grants, the codes and the sessions live in each parent's own database, so another parent's entry, grant or session identifier does not exist there. The broker also requires the child's settings to name the caller as its parent. A tenant name or tenant identifier is never accepted where an entry identifier is expected. |
| The admin screens get another parent's child | Every page and action under `/Admin/children/{id}` answers `404` and changes nothing, whether `{id}` is that child's entry identifier, tenant identifier or tenant name. Bulk actions skip identifiers that are not in the parent's registry, and an access rule cannot name another parent's child or remove another parent's rule. |
| Delegated access to another parent's child | `/delegated-access/open` and `/authorize` issue a code only for a child in the caller's registry that a grant covers. A code is bound to one child, its parent and the browser's PKCE verifier, so another parent's child cannot redeem it. |
| A session of one hierarchy shown to another | A child validates and ends sessions only with its own parent. Another parent's session identifier is unknown there, and a child cannot end a session of a child of another parent. |
| A sign-in carried from one tenant to another | Users, cookies and data protection keys belong to each tenant. Cookies are host-only, and a cookie copied to another tenant, even under that tenant's cookie name, does not sign in. Entering another parent's child sends the browser to that parent's sign-in page. |
| Outbound requests | The egress guard refuses requests from a parent or a child to the host of any tenant of the application, before any DNS lookup, and to internal addresses after it. |
| The platform screens | They run only in the Default tenant. A parent's request for them is refused. |
| The data | `DatabasePerChild` gives each child its own database and login; `SchemaPerChild` its own schema and login; `SqlitePerChild` its own file. `TablePrefixPerChild` shares the pool's login, so `OrchardCore.Queries.Sql` is blocked in such children. |

## Configuration

The module reads the `TenantHierarchy` section of the **application** configuration. It is host configuration on purpose: tenant configuration cannot change it.

| Key | Default | Meaning |
| --- | --- | --- |
| `PlatformDomain` | The host of the request to the Default tenant | Parent hosts are `{slug}.{PlatformDomain}`. May carry a port, for example `localhost:5000`. |
| `Scheme` | `https`; in development, the scheme of the request | The scheme of the tenant addresses the module builds |
| `UseHostPrefixedCookies` | On, except in development | Gives parent and child cookies the `__Host-` prefix. Needs HTTPS. |
| `ReservedSlugs` | Empty | More slugs no tenant may use, in addition to the built-in list (`admin`, `www`, `api`, `mail`, `login` and others) |
| `Egress:Enabled` | `true` | Turns the egress guard on |
| `Egress:BlockPrivateNetworks` | `true` | Refuses loopback, link-local, private and shared addresses |
| `Egress:AllowedHosts` | Empty | Hosts that are always allowed, for example a local model server |
| `DatabasePools:{name}:DatabaseProvider` | | `SqlConnection`, `Postgres`, `MySql` or `Sqlite` |
| `DatabasePools:{name}:ConnectionString` | | A login that can create databases, schemas and logins |
| `DatabasePools:{name}:RetainRemovedDatabases` | `true` | Renames a removed child database to `{name}_removed_{timestamp}` instead of dropping it |

```json
{
  "TenantHierarchy": {
    "PlatformDomain": "platform.com",
    "Egress": {
      "AllowedHosts": [ "ollama.internal" ]
    },
    "DatabasePools": {
      "firms": {
        "DatabaseProvider": "Postgres",
        "ConnectionString": "Host=db;Username=provisioner;Password=..."
      }
    }
  }
}
```

```text
TenantHierarchy__PlatformDomain=platform.com
TenantHierarchy__DatabasePools__firms__DatabaseProvider=Postgres
TenantHierarchy__DatabasePools__firms__ConnectionString=Host=db;Username=provisioner;Password=...
```

### Parent policy

The platform writes the policy into the parent's shell settings from the **Policy** screen. It can also be set in configuration as `OrchardCore:{tenant}:TenantHierarchy:Policy:{key}`.

| Key | Default | Meaning |
| --- | --- | --- |
| `MaxChildren` | `100` | The quota, checked under a distributed lock |
| `ChildHostPattern` | `{business}.{parent host}` | Must start with `{business}.`; no wildcard, list or path |
| `Recipes` | Every setup recipe | The setup recipes a child can start from |
| `DatabaseStrategy` | `SqlitePerChild` | `SqlitePerChild`, `DatabasePerChild`, `SchemaPerChild` or `TablePrefixPerChild` |
| `DatabasePool` | | A pool from `TenantHierarchy:DatabasePools` |
| `BlockedFeatures` | Empty | More features blocked in the children |
| `DeniedLocalPermissions` | Empty | Permissions the children's own users never get, for example `ManageRecipes` |
| `RequireMfa` | `false` | The parent sign-in must have used two-factor authentication |
| `SessionValidationInterval` | `00:02:00` | How often a child checks a session with the parent |
| `SessionIdleTimeout` / `SessionLifetime` | `00:30:00` / `08:00:00` | When a session ends |
| `SwitcherMode` | `Hosted` | `Hosted` or `Embedded` |
| `Labels:Parent`, `Labels:Child`, `Labels:Children` | Parent tenant, Child tenant, Child tenants | The words the screens show |
| `FeatureProfiles` | Empty | The feature profiles of the platform, by id or name, that plans of the children may use |
| `RemovalGraceDays` | `0` | Days a removed child stays suspended and restorable |

## Databases and provisioners

| Strategy | Provisioner | What it creates |
| --- | --- | --- |
| `SqlitePerChild` | Built in | A SQLite file in the child's own folder |
| `DatabasePerChild` | SQL Server, PostgreSQL | A database and a login that owns it. On PostgreSQL, `CONNECT` on the database is revoked from `PUBLIC`. |
| `SchemaPerChild` | SQL Server, PostgreSQL | A schema in the pool's database and a login that owns it. On PostgreSQL the login may also connect to the database and create schemas in it, which YesSql asks for at every start. |
| `TablePrefixPerChild` | Any provider | A random table prefix in the pool's database |

Names are derived from the opaque tenant name (`th_u_...`) and checked to hold only letters, digits and underscores; passwords hold letters and digits only. Removing a child drops its schema, or renames or drops its database, and drops its login.

To support another server, implement `CrestApps.OrchardCore.TenantHierarchy.Services.IChildTenantDatabaseProvisioner` and register it as a host singleton:

```csharp
builder.Services.AddSingleton<IChildTenantDatabaseProvisioner, MySqlChildDatabaseProvisioner>();
```

`CanProvision` says whether the provisioner handles a strategy and pool, `ProvisionAsync` returns the provider, connection string, table prefix, schema and the name of what it created, and `DeprovisionAsync` removes it after Orchard Core dropped the tenant tables.

A step-by-step build guide for AI agents and developers, with the naming, credential and removal rules and the tests to write, lives in the repository at `.agents/skills/crestapps-tenant-database-provisioner`.

## Permissions

| Permission | Allows |
| --- | --- |
| `ManageTenantHierarchy` | Platform screens (Default tenant) |
| `ViewChildTenants` | The child tenants list. Implied by the next five. The activity needs the audit trail's `ViewAuditTrail`. |
| `CreateChildTenants` | Create, retry and discard child tenants |
| `ManageChildTenants` | Edit, suspend, keep suspended, resume and reload |
| `ManageChildFeatures` | Enable and disable features in a child |
| `RemoveChildTenants` | Remove and restore |
| `ManageChildAccess` | Access grants |
| `EnterChildTenants` | Base gate for opening a child; a grant is still needed |

When a tenant becomes a parent, a parent-wide grant gives the parent's **Administrator** role the child role **Administrator** in every child.

## Access grants in recipes and deployment plans

On a parent, the `TenantHierarchyAccessGrants` recipe step (`AccessGrantsStep`) adds or updates access grants through `AccessGrantManager`, as the **Access** screen does: a user is found by user name or email, a role must exist, and a grant for the same user or role and child is updated instead of added again. A grant without a child covers every child; a child is named by its registry `ChildEntryId`, or by its `ChildSlug` when that entry id isn't known on the site. The **Child tenant access** deployment step (`AccessGrantsDeploymentStep`, *Tenants*) writes every grant in that shape, with the user or role by name. Grants carry no secret; user ids, codes and sessions stay on the site.

```json
{
  "name": "TenantHierarchyAccessGrants",
  "Grants": [
    { "PrincipalType": "Role", "Principal": "Administrator", "ChildRoles": [ "Administrator" ] },
    { "PrincipalType": "User", "Principal": "ana", "ChildEntryId": "4entry0000000000000000001", "ChildSlug": "north", "ChildRoles": [ "Editor" ] }
  ]
}
```

## Child tenant owners in recipes and deployment plans

On a parent, the `TenantHierarchyChildOwners` recipe step (`ChildOwnersStep`) sets the owner of children that exist. A child is named by its `ChildEntryId`, or by its `ChildSlug` when that entry id isn't known on the site. An empty `Owner` takes the owner away. The step never creates a child, and reports a child or an owner it cannot find as an error of the recipe. The **Child tenant owners** deployment step (`ChildOwnersDeploymentStep`, *Tenants*) writes the owner of every child that has one.

```json
{
  "name": "TenantHierarchyChildOwners",
  "Owners": [
    { "ChildEntryId": "4entry0000000000000000001", "ChildSlug": "north", "Owner": "Content:4client000000000000000001" }
  ]
}
```

## Child tenant plans in recipes and deployment plans

On a parent, the `TenantHierarchyChildPlans` recipe step (`ChildPlansStep`) sets the plan of children that exist. A child is named as in the step above. A `Plan` of `null` takes the plan away. The feature profile is checked against the parent's policy, by id or by name. The **Child tenant plans** deployment step (`ChildPlansDeploymentStep`, *Tenants*) writes the plan of every child that has one, except plans with a `ManagedBy`, which another module keeps up to date.

```json
{
  "name": "TenantHierarchyChildPlans",
  "Plans": [
    {
      "ChildSlug": "north",
      "Plan": {
        "Name": "Starter",
        "FeatureProfile": "starter",
        "Limits": { "Storage": 10737418240 },
        "Exceptions": [ { "Kind": "Storage", "Limit": 21474836480, "EndsOn": "2027-06-30", "Reason": "Importing old courses" } ]
      }
    }
  ]
}
```

## Create and change child tenants from a module

Another module, such as one that sells sites, uses `IChildTenantProvisioner` from `CrestApps.OrchardCore.TenantHierarchy.Abstractions`. The workflow tasks below use the same contract, so both follow the same rules: the parent's policy and limits apply, and the audit trail names the `HierarchyActor` the caller gives.

Every call makes sure of a state instead of making a change, so a caller that crashed or retries repeats it safely.

| Method | What it does |
| --- | --- |
| `GetRecipeNamesAsync` | Returns the setup recipes the policy allows. |
| `CheckAsync` | Checks a request and returns its errors and the full address, without reserving anything. A policy with no room for another child is an error under `MaxChildren`. |
| `EnsureCreatedAsync` | Creates and sets up the child, or finds the one an earlier call made by its `CreationKey`, or by its address and owner. Two calls at once create one child. |
| `EnsureSuspendedAsync` | Suspends the children of the target. One that is suspended already keeps who suspended it. |
| `EnsureResumedAsync` | Resumes the children of the target, except those a person suspended. |
| `EnsureRemovedAsync` | Suspends and removes the children of the target, or schedules the removal when the policy has a restore period. A child that is gone already counts as done. |
| `GetFeatureProfilesAsync` | Returns the feature profiles the policy allows. |
| `EnsurePlanAsync` | Gives the children of the target a plan, and returns which features are on that it doesn't include. |
| `EnsureAdministratorInvitedAsync` | Invites the first administrator of a child by e-mail. Somebody who was sent an invitation that still works, or who accepted one, gets no second e-mail. |
| `FindByOwnerAsync` | Returns the children of a record with their live state. |
| `FindByCreationKeyAsync`, `FindByTenantNameAsync` | Return the child made with a `CreationKey`, or with a tenant name, with its live state. |

The contract is registered only in a parent tenant. A module that also runs in other tenants injects `IEnumerable<IChildTenantProvisioner>` and uses the first one, if any.

To hear what happens to children, whoever caused it, register an `IChildTenantObserver`:

```csharp
services.AddScoped<IChildTenantObserver, SoldSiteObserver>();
```

It has `CreatedAsync`, `FailedAsync`, `SuspendedAsync`, `ResumedAsync` and `RemovedAsync`, and you implement only the ones you need. An observer runs while the child is locked and in the same unit of work, so keep it short and never change the child from it. An observer that throws is logged and does not undo the change.

## Workflow tasks

In a parent tenant with **Workflows** on, three tasks in the **Tenant hierarchy** category look after child tenants. They run through the same services as the screens, so the parent's policy and limits apply, and the audit trail records the workflow, as `Workflow: {name}`, instead of the user whose request happened to start it.

The tasks exist only in a parent tenant, by design. The operations of a parent run in that parent: its workflow knows its own customers and invoices, and changes only its own children. There are no such tasks in the Default tenant, whose administrators manage parents in the **Tenant hierarchy** screens.

| Task | Fields | What it makes sure of |
| --- | --- | --- |
| **Create Child Tenant** | `DisplayName`, `Slug`, `Description`, `RecipeName`, `Owner` | The child exists and is set up. The host and the database come from the policy. `RecipeName` may be empty when the policy allows one recipe. |
| **Suspend Child Tenant** | `TenantName`, `Owner`, `AllOfOwner`, `Reason` | The child is suspended. |
| **Resume Child Tenant** | `TenantName`, `Owner`, `AllOfOwner`, `IncludeSuspendedByPerson` | The child is running, unless a person suspended it. |

Every text field takes Liquid. `Owner` is written as `Kind:Id`, for example `Content:{{ Workflow.Input.ReferenceId }}`. `TenantName` takes the tenant name, the slug or the registry entry id. Each task writes a result to the workflow output under `OutputName` (`ChildTenant` when it is empty), and ends with one of three outcomes:

| Outcome | Meaning |
| --- | --- |
| **Done** | The child is as the task wants it. |
| **Busy** | Nothing is wrong, but another run is setting up, changing or removing the child, and it took longer than the task waits, or a new site is still starting for the first time. Connect it to a **Timer** event of a minute, and that back to the task. |
| **Failed** | The task cannot do it. A repeat gives the same answer until somebody changes something. |

| Task | Output |
| --- | --- |
| Every task | `Error`, the reason when the task ends with **Busy** or **Failed**, and `Busy` |
| Create | `Created` (whether this run created it), `EntryId`, `TenantName`, `Name`, `Slug`, `Address`, `Status`, `State`, `Owner` |
| Suspend and resume | `Changed`; `ChildTenants`, a list with the same values for each child, plus `Changed`, `Error`, `SuspendedBy`, `SuspensionReason` and `SuspendedByPerson`; and `Skipped`, a list in the same form of the owner's children that could not be changed |

Read it in a later activity with, for example, `{{ Workflow.Output.ChildTenant.Address }}`. The output never holds a password, a token or a connection string. The bootstrap administrator of the child is disabled after setup, as for a child a person adds, and the parent's users open the child through [delegated access](#delegated-access).

The tasks can be repeated:

- **Create** recognizes its own request when the workflow retries it, and otherwise a child at the same address with the same owner. It then continues: a child whose setup never ran or was interrupted is set up, one whose setup failed before its site existed is removed and created again, and one that is ready is left alone. Two runs at once wait for each other and create one child. An address that belongs to another owner, or to a child without an owner, fails the task.
- **Suspend** and **Resume** succeed without a change when the child already is in that state. A child whose setup failed or that is being removed counts as suspended when its site is offline; neither can be resumed by a task. One that is being removed while its site is still online cannot be suspended, so the task ends with **Failed**.
- They never guess. A name that is unknown, a child that does not belong to the `Owner` that is given as well, and an owner with several children that can change all fail the task and change nothing. Turn on `AllOfOwner` to change every child of the owner. A field whose Liquid gives nothing fails the task too.
- A leftover does not get in the way. A child of the owner whose setup failed, that is being removed or that the platform took away is listed under `Skipped`, and the task changes the one that is in use.

**Resume Child Tenant** resumes only children a workflow suspended. For a child a person suspended, or [keeps suspended](#who-suspended-a-child), it ends with **Failed**, and `Error` says who and why. Turn on `IncludeSuspendedByPerson` (**Also resume sites suspended by a person**) to resume those too.

The create task waits for the setup, which can take a minute. Start it from an event that runs in the background, not from a page a visitor is waiting for. Whoever can edit workflows can run these tasks, so give **Manage workflows** in a parent with the same care as **Create child tenants**.

### Example: close a site while an invoice is overdue

With [Transactions](transactions.md) on, two workflows close a client's site while an invoice is overdue. In both, `Owner` is the record of the transaction, `Content:{{ Workflow.Input.ReferenceId }}`.

1. **Transaction overdue** → **Suspend Child Tenant**, with a `Reason` such as `An invoice is overdue`.
2. **Transaction settled** → **If/Else** → on **True**, **Resume Child Tenant**.

The **If/Else** is needed because the client can have another invoice that is still overdue. It asks a query. With the **SQL Queries** feature on, add a query named `OverdueOfRecord` under **Search** → **Queries** → **All queries**:

```sql
SELECT DueUtc FROM Transaction_TransactionIndex
WHERE ReferenceId = @referenceId AND Status IN (1, 2) AND OutstandingAmount > 0 AND DueUtc < now()
```

`1` and `2` are the statuses `Outstanding` and `PartiallyPaid`. The condition of the **If/Else** is true when nothing is left:

```js
Array.from(executeQuery('OverdueOfRecord', { referenceId: input('ReferenceId') })).length === 0
```

An invoice that is due today counts as overdue in this query. The site then stays closed until that one is settled too.

## Deployment

- Give every tenant its own host name, never a path prefix: `{firm}.platform.com` for parents and `{business}.{firm}.platform.com` for children. This needs wildcard DNS, a certificate for `*.platform.com` and one for `*.{firm}.platform.com` per parent.
- Serve every tenant over HTTPS, so the `__Host-` cookies work.
- Give the Default tenant its own host name too, such as `platform.com`. Then no unknown host reaches it at all; the [pages for unavailable addresses](#unavailable-addresses) cover the case where it has none.
- Register the platform domain in the private section of the Public Suffix List, so one parent's children cannot set cookies for another parent or make same-site requests to it.
- With several nodes, use `OrchardCore.Tenants.Distributed`, a shared shell settings store (the shells database or Azure Blob) and a shared data protection key ring.
- Background tasks run only for tenants that have served a request since the process started.

## Not included

- A federated OpenID Connect mode for children that run in another application.
- Custom domains for children.
- An idle-release service for inactive children, and metrics.

## Troubleshooting

| Symptom | Cause and fix |
| --- | --- |
| The platform and parent screens say **The host guards are not installed** | `AddTenantHierarchy()` is not called in `Program.cs`. Add it and restart. |
| An outbound request fails with *it is the address of a tenant of this application* | The egress guard refused a request from a parent or a child to one of the application's own tenants. Tenants of a hierarchy do not call each other over HTTP; module code that must reach a parent or child goes through `ITenantHierarchyBroker`. |
| An outbound request to an internal address fails | `Egress:BlockPrivateNetworks` refuses loopback, link-local, private and shared addresses. Add the host to `Egress:AllowedHosts`, for example a local model server. |
| Signing in to a parent or a child loops back to the sign-in page | The `__Host-` cookies need HTTPS. Serve every tenant over HTTPS, or turn `UseHostPrefixedCookies` off only on a test machine. |
| A `TenantHierarchyAccessDeniedException` is logged | Code in one tenant tried to reach another tenant outside the broker. The log names both tenants. It is the guard working; find the module that made the call. |
| A workflow task ends with **Failed** | The `Error` of its output says why, for example that the owner has several child tenants or that the limit is reached. Fix it and run the workflow again; the task continues where it stopped. |
| A child's setup fails | The application log has the error. A database strategy needs a pool whose login can create databases, schemas and logins. Fix it, then click **Retry**. |
| A child shows **Setup failed**, but **Retry** and **Discard** are missing | Its site exists, so neither may remove it. Choose **Manage** → **Suspend**, then **Resume** to finish the setup, or **Remove** to delete the site. |
| Users are signed out when a request reaches another node | The nodes do not share a data protection key ring or the shell settings. See [Deployment](#deployment). |
| The address of a suspended child shows the platform's sign-in page | The application runs without `AddTenantHierarchy()`, so the host doesn't answer for it. |
