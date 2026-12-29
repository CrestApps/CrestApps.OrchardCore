---
sidebar_label: Users
sidebar_position: 1
title: Users
description: Enhanced user management with display name customization and avatar support for Orchard Core.
user_manual:
  - user-manual/administration/users
---

| | |
| --- | --- |
| **Feature Name** | Users Core Components |
| **Feature ID** | `CrestApps.OrchardCore.Users` |

Extends the Orchard Core Users module by adding functionality to cache users.

<YouTube video="users-roles" title="Video overview of users, roles, names and avatars" />

:::note[Note]
This feature is enabled by dependency only.
:::

## Reusable user picker

The module ships a reusable **`UserPicker`** view component: a searchable user selector you can drop into any admin screen so an operator can find and select one or more users, instead of typing an id. It shows the top matches and filters as you type (server-side search), and it resolves the currently-selected users so their display names appear when the picker first renders.

Invoke it from a Razor view:

```razor
@await Component.InvokeAsync("UserPicker", new
{
    name = Html.NameFor(m => m.OwnerUserId).ToString(),
    selectedValues = new[] { Model.OwnerUserId },
    valueType = "userId",
    multiple = false,
    buttonText = T["Select a user"].Value,
    searchPlaceholder = T["Search users"].Value,
})
```

Parameters:

| Parameter | Purpose |
| --- | --- |
| `name` | The form field name the selection posts under. Use `Html.NameFor(...)` inside a display driver so the value binds back under the driver's prefix. |
| `selectedValues` | The currently-selected values (matching `valueType`), used to pre-populate the picker. |
| `valueType` | What the picker stores and posts: `userId` (default), `userName`, or `normalizedUserName`. |
| `multiple` | Allow more than one user to be selected. |
| `roles` | Restrict the searchable users to these role names. |
| `label`, `buttonText`, `searchPlaceholder` | Optional display text. |

The picker is backed by the shared user-search endpoint (`Admin/api/crestapps/users/search`, which returns the top 50 enabled matches) and renders through the shared **`ItemSelector`** component, so the **CrestApps Resources** feature must be enabled wherever the picker is used.

The endpoint answers only users who hold the **Search users in user pickers** permission (`SearchUsers`, `UserSearchPermissions.SearchUsers` in `CrestApps.OrchardCore.Users.Abstractions`). `AccessAdminPanel` implies it, so every role that can open the admin panel keeps its pickers, while a signed-in storefront customer gets `403 Forbidden`. An access that a handler grants only for one request, such as the worker access to the **My work** pages, does not include it.

Modules that look up users for their own pickers use the same search through `IUserSearchService` (`CrestApps.OrchardCore.Users.Abstractions`): `SearchAsync(UserSearchQuery)` finds enabled users by user name (and e-mail when `MatchEmail` is set), optionally in some roles, ordered by user name; `GetAsync(userIds)` resolves the users behind stored ids. Register it with `services.AddUserSearchService()` from `CrestApps.OrchardCore.Users.Core`; the service does not authorize, so the endpoint that exposes it checks `SearchUsers` or its own permission first. Calendars, Assets and the report designer use it.

For example, the [Messaging Workspace](../omnichannel/messaging-workspace.md) uses `UserPicker` to choose the agent an SMS number routes inbound messages to.

## Role grants

`IRoleGrantService` (`CrestApps.OrchardCore.Users.Abstractions`) puts users in roles on behalf of the things that grant them, such as a membership or a subscription. Register it with `services.AddRoleGrants()` from `CrestApps.OrchardCore.Users.Core`; it is safe to call from every module that grants roles.

- `GrantAsync(userId, roleName, source, sourceId)` records the grant and puts the user in the role when they are not in it.
- `RevokeAsync(userId, roleName, source, sourceId)` removes the grant, and takes the user out of the role only when no other source still grants it and a grant put them in it. A role the user was in before any grant is kept. It then updates the user's security stamp.
- `ListAsync(userId)` lists the grants.

Grants are kept on the user's account (`UserRoleGrants`), so no table is added. A module that granted roles before grants were recorded registers an `IRoleGrantSource`, which reports those grants the first time the service touches a user. Memberships and Subscriptions use it.

## User Audiences

The **User audiences** feature (`CrestApps.OrchardCore.Users.Audiences`) lets administrators define audiences, groups of people chosen by rules, that other features target, such as required learning. **Content** → **User audiences** lists them beside the audiences modules register in code (`IUserAudienceProvider`, such as `Staff`), shows the people in each one, and edits the ones administrators define. Its permission is `ManageUserAudiences`.

<YouTube video="staff-user-audiences" title="Video of adding a user audience" start={79} end={119} />

An audience has a technical name that never changes, a name, a description, a join (a person matches every rule, or any one) and rules. A rule is a rule source with the values chosen (a person matches any of them) and, for some sources, a number.

| Rule source | Registered by | Matches |
| --- | --- | --- |
| `Role` | Users | Users in any of the roles |
| `Team` | Teams | Members of the teams today, with their sub-teams |
| `StaffHireDate` | Staff | Active staff linked to a user, hired at least the number of days ago (on the site's day) |
| `StaffEmploymentType` | Staff | Active staff linked to a user, with any of the employment types |
| `SkillHolder` | Skills | People who hold the skills today, themselves or through their staff record |
| `CertificationHolder` | Skills | People with a valid record of the certifications |
| `CourseLearner` | Learning | People enrolled in the courses, active or completed |
| `CohortMember` | Users (Cohorts) | People in any of the cohorts |

Code reads audiences through `IUserAudienceService` (`CrestApps.OrchardCore.Users.Abstractions`), registered by the feature with `services.AddUserAudiences()`:

- `ListAsync()` lists every audience, the module ones and the defined ones.
- `GetMembersAsync(name, skip, take)` pages the user ids of the members, with their count.
- `IsMemberAsync(name, userId)` checks one person without listing the others.
- `FindDefinitionAsync`, `SaveDefinitionAsync` (which returns the reasons a definition is refused) and `DeleteDefinitionAsync` manage the defined ones.

A module adds a kind of rule by implementing `IUserAudienceRuleSource` (`Name`, `DisplayName`, an optional `NumberLabel`, `GetOptionsAsync`, `ResolveUserIdsAsync` and, when it can check one person faster, `IsMatchAsync`) and registering it with `services.AddUserAudienceRuleSource<T>()`. Registering it costs nothing when the feature is off. Membership is worked out when it is read, so it is always current; a feature that reacts to people joining or leaving an audience reconciles on a schedule.

The `UserAudiences` recipe step creates or updates defined audiences by name, and the **User audiences** deployment step exports them:

```json
{
  "name": "UserAudiences",
  "Audiences": [
    {
      "name": "field-veterans",
      "displayName": "Field veterans",
      "join": "All",
      "rules": [
        { "source": "Team", "values": ["<team id>"] },
        { "source": "StaffHireDate", "number": 30 }
      ]
    }
  ]
}
```

## Cohorts

The **Cohorts** feature (`CrestApps.OrchardCore.Users.Cohorts`, depends on User Audiences) keeps cohorts: named groups of people an administrator keeps by hand, such as "2026 new hires", beside the audiences, whose rules decide who is in them. **Content** → **Cohorts** creates, renames and deletes them, lists their people, adds people with the user picker or many at once (user names or e-mail addresses, one per line), and removes them. Its permission is `ManageCohorts`.

Teams are not cohorts: a team is a part of the organization (a tree with a kind, a time zone and an address) whose members other modules supply, while a cohort is a flat list of any users, staff or not.

Code reads and changes cohorts through `ICohortService` (`CrestApps.OrchardCore.Users.Abstractions`), registered by the feature with `services.AddCohorts()`:

- `PageAsync`, `ListAsync`, `FindByIdAsync` and `FindByNameAsync` read cohorts; names are unique without regard to case.
- `CreateAsync`, `UpdateAsync` and `DeleteAsync` return the reasons a change is refused. A cohort something uses (an `ICohortUsage`, registered with `services.AddCohortUsage<T>()`) cannot be deleted.
- `PageMembersAsync`, `CountMembersAsync`, `ListMemberIdsAsync`, `ListForUserAsync` and `IsMemberAsync` read members.
- `AddMembersAsync` and `RemoveMembersAsync` return the people who actually joined or left, and tell each `ICohortMembershipObserver` (registered with `services.AddCohortMembershipObserver<T>()`) about only them, after the change is flushed. A deleted user leaves every cohort.

Cohorts and their members are documents of the `Cohorts` collection, one per cohort and one per member, with `CohortIndex` and `CohortMemberIndex`, so a cohort of thousands is paged from its index.

The feature registers the `CohortMember` audience rule (**Cohort member**), so every feature that targets audiences (required learning, layer rules, user pickers) can target cohorts. Learning links courses and learning paths to cohorts directly; see [enrollment by cohort](learning.md#enrollment-by-cohort).

The `UserCohorts` recipe step creates or updates cohorts, matched by id and then by name, and adds the people it names by user name or e-mail; people already in a cohort stay. The **Cohorts** deployment step exports every cohort with its people by user name:

```json
{
  "name": "UserCohorts",
  "Cohorts": [
    {
      "Id": "new-hires-2026",
      "Name": "2026 new hires",
      "Description": "Everyone who started this year",
      "Members": ["ana", "ben@example.com"]
    }
  ]
}
```

## My account

The **My account** feature (`CrestApps.OrchardCore.Users.Account`, turned on by the modules that need it, such as Commerce and Tickets) is the site's "my account" area: `/account` (route `CommerceAccount`, signed-in users only), a **My account** link in Orchard Core's user menu, and the `commerce-account` navigation menu that modules add their pages to with a `NamedNavigationProvider` (`UsersConstants.Account.MenuName`). Each page renders the `CommerceAccountPage` shape (`UsersConstants.Account.PageShape`), which frames it with the `CommerceAccountNavigation` menu; the home page shows a tile per page (`AccountOverview` shape). Both list the items in order of their positions (`AccountMenuItems.Arrange`, with Orchard Core's `FlatPositionComparer`), since Orchard Core's navigation manager leaves a named menu in the order its providers were registered. The names come from when the area belonged to Commerce and are kept, so themes and modules that use them keep working.

Orchard Core's **Profile** item of the user menu opens the user's editor in the admin. On the site's pages (the `Detail` display type) the module's `UserMenuItems-Profile.Detail` template shows it only to people who may open the admin (`AccessAdminPanel`), so a customer or portal user is never sent to an admin page they cannot open; they use **Account**. The admin's user menu keeps Orchard Core's item.

## Site notifications

With Orchard Core's **Notifications** feature on, the module adds the site's **Notifications** page (`/notifications`, route `UserNotifications`, `UsersConstants.Notifications.RouteName`), where a signed-in user reads their own notifications without the admin, where the notification center is. It needs the Notifications module's **Manage notifications** permission, which signed-in users have by default, and is linked as **Notifications** in the user menu on the site's pages and, with My Account on, in the account menu, framed as an account page.

The page is not a second inbox: it uses the Notifications module's own pieces.

- It reads the user's notifications with `INotificationManager`, newest first, all or unread only, a page at a time, and hides those an `INotificationVisibilityHandler` hides.
- It renders each with the module's `Notification` shape in the `Header` display type, the one of the navbar bell, so a module's display driver or `Notification-{Type}.Header.cshtml` template for its notification type shows there too.
- Each notification's link is the module's open endpoint (`/Notifications/Open/{id}`), which marks it read and goes to its URL.
- **Mark all as read** calls `INotificationManager.MarkAsReadAsync` for the user's unread notifications, which also refreshes the navbar's count.

The unread count and the newest unread notifications are the module's own bell in the navbar, on the site's pages too when the theme renders the `Navbar` shape.

The **Notification preferences** page (`/notifications/preferences`, route `UserNotificationPreferences`, `UsersConstants.Notifications.PreferencesRouteName`), linked from the Notifications page, lets a user choose how notifications reach them without the admin. It edits the Notifications module's own `UserNotificationPreferencesPart`, the one the module's profile editor edits, with its rules (`UserNotificationPreferencesForm`): the methods the user receives at all (a method turned off is in `Optout` and off for every type), and the methods on for each registered notification type, of which `NotificationTypePreferences` keeps only the choices that differ from the type's defaults. Notifications always reach the notification center; with no delivery method (e-mail, SMS) on, the page says there is nothing to choose. It needs **Manage notifications** like the Notifications page, and is framed as an account page with My Account on.

## User Display Name

| | |
| --- | --- |
| **Feature Name** | User Display Name |
| **Feature ID** | `CrestApps.OrchardCore.Users.DisplayName` |

Provides a way to display a user's display name, built from a display name, first, middle and last name
stored on the user (`UserFullNamePart`), according to the site setting under **Settings** → **User display name**
(`DisplayNameSettings`). The setting page requires the `ManageDisplaySettings` permission (*Manage the user display
name settings*), which is granted to the **Administrator** role by default. The name boxes on the user editor are
shown only to users who hold `EditUsers` for that user.

How administrators choose the format, require name parts and set a person's name is described in the User Manual:
[Users, Display Names and Avatars](../user-manual/administration/users.md).

| Format (`DisplayNameSettings.Type`) | Result |
| --- | --- |
| `Username` (default) | The user name. |
| `DisplayName` | `UserFullNamePart.DisplayName`, or the user name when it is empty. |
| `FirstThenLast` | First, middle (when used) and last name, or the user name when all are empty. |
| `LastThenFirst` | `Last, First Middle`, or the user name when all are empty. |
| `Other` | A Liquid template with `User`, `FirstName`, `MiddleName`, `LastName`, `DisplayName` and `UserName` in scope. |

Each name part (`DisplayName`, `FirstName`, `MiddleName`, `LastName` on `DisplayNameSettings`) is `None`,
`Optional` or `Required`, which controls whether the user editor shows the box and whether it is validated.

If you want to display the user display name in your project via code, you may do so by using the `IDisplayNameProvider` interface.

### Liquid Support

When the "Liquid" feature is enabled, a new helper to display the user's display name will become available (i.e, `display_name`). Here is an example:

```
{{ Model.User | display_name }}
```

### Enhanced User Search

When both the `Users` and `User Display Name` features are enabled, the search functionality within the Users UI will expand to include fields such as display name, first name, middle name, or last name in the search results.

Additionally, when the `UserPickerField` field is used, the display text will show the display name.

### Re-indexing Users

A recipe step is available to re-index users. This step will update all enabled users by default using a batch size of 250. To re-index all of your users run the following recipe:

```json
{
  "steps": [
    {
        "name": "indexUsers",
        "includeDisabledUsers": false,
        "batchSize": 250
    }
  ]
}
```

The `includeDisabledUsers` parameter within the `indexUsers` step is optional and allows for the indexing of disabled users if desired. Moreover, the `batchSize` parameter provides the ability to adjust the update batch size. The default value is set at 250 and can be increased to 1000 if necessary.

## User Avatar

| | |
| --- | --- |
| **Feature Name** | User Avatar |
| **Feature ID** | `CrestApps.OrchardCore.Users.Avatars` |

Provides a way to display a user's avatar.

Avatar settings live under **Settings** → **User avatars** (`UserAvatarOptions`: `Required`, `UseDefaultStyle`) and
require the `ManageAvatarSettings` permission (*Manage the avatar settings*), granted to the **Administrator** role by
default. The avatar box on the user editor accepts only image extensions allowed by the media options and is shown
only to users who hold the Orchard Core `ManageMedia` permission. See the
[User Manual](../user-manual/administration/users.md#avatars) for the administrator steps.

## Sign in with an email code

| | |
| --- | --- |
| **Feature Name** | Sign in with an email code |
| **Feature ID** | `CrestApps.OrchardCore.Users.EmailCodeSignIn` |

Adds **Email me a sign-in code** to the login form (`EmailCodeLoginFormDisplayDriver`) and the pages `sign-in/email` (`EmailSignIn`) and `sign-in/email/code`. `EmailSignInCodes` keeps a SHA-256 hash of each six-digit code in `IDistributedCache`, per tenant, for ten minutes and five tries, and limits sends to three per email and ten per client address every fifteen minutes. The request page answers the same way for any email, and the code page is rendered from the post, so the email is never in a URL. Users who are disabled, locked out or have two-factor authentication on are not signed in by a code. A successful code confirms the user's email. It depends on Orchard Core Users and Email.

## Session Policy

| | |
| --- | --- |
| **Feature Name** | Session Policy |
| **Feature ID** | `CrestApps.OrchardCore.Users.SessionPolicy` |

Ends sessions that sit idle or last too long, and sets the password length and the lockout after failed sign-ins. Set it under **Settings > Security > Session policy**, with the `ManageSessionPolicy` permission (security critical). It depends on Orchard Core Users.

| Setting | What it does |
| --- | --- |
| **Idle minutes** | After this many minutes without activity, people sign in again. What an open page asks for on its own is not activity. 0 for no limit. |
| **Absolute hours** | After this many hours since signing in, people sign in again, however active they were. 0 for no limit. |
| **Minimum password length**, **Different characters** | The fewest characters, and different characters, a new password may have. A value below ASP.NET Core Identity's default (6 and 1) keeps the default, as does 0; Identity's digit, case and symbol rules stay on. |
| **Failed sign-ins before a lockout**, **Lockout minutes** | After this many wrong passwords in a row, the next one locks the account for this long. 0 keeps Identity's default (5 tries, 5 minutes). |

Identity reads the password and lockout rules once per tenant, so saving a change to them reloads the tenant. The limits are kept in the sign-in cookie: it records when the person signed in, which a sliding renewal does not move, and when the session was last used (written at most once a minute, and more often with an idle limit under four minutes). A cookie issued before the policy was turned on counts from when it was issued.

A request a page makes on its own is not the person's activity: the check-in of a ticket page, the refresh of a board, the dispatch board, the adherence board, the messaging workspace or the Contact Center dashboards, the calendar reminders, the menu counts, the keep-alive of an activity being completed, and every SignalR connection. Put `[NotUserActivity]` (`CrestApps.OrchardCore.Users.NotUserActivityAttribute`, in `Users.Abstractions`) on each controller action, minimal API handler and hub your scripts call on a timer. Never put it on the action that opens the page itself. When a request fails or finds nothing and the site runs it again as its error page, that second run is not counted either, so a marked request stays uncounted whatever it answers. In this repository `PolledEndpointArchitectureTests` lists every script that repeats a request, and fails on a new one until its endpoints are marked or the reason why they needn't be is written down. The policy still ends such a session when it sat idle or lasted too long, but does not record the request as its last use, so a page left open does not keep an idle session alive.

Work that sends nothing but such requests counts as idle too: a dispatcher who only watches the board signs in again after the idle limit. Filtering a board or searching the inbox uses the same requests as the refresh, so that alone does not count either. Set **Idle minutes** above the longest such stretch when that matters. A course player's time report does count, because the learner is reading or watching. So does typing on the page that completes an activity, in the messaging workspace and in an AI chat, building a report, and a click or key in the soft phone: the page reports it at most every 15 seconds. Only talking to an AI assistant by voice doesn't.

**A phone call keeps its agent signed in.** While a person is on a connected call, or has one on hold, none of their sessions is idle, and the idle time starts when the call ends. The limit on the whole session still applies. The Telephony module answers this from its own call records, and asks the phone provider about each one, so a record that never got its end keeps nothing open: such a call counts until the provider last confirmed it. A call that is ringing, a call that nobody answered and the wrap-up after a call don't count.

**When the provider can't be reached, an answered call counts for up to four hours after it started** (`ClientRecordedCallMaxAge`), even if it ended in the meantime. After that, or once the provider answers that the call is over, the idle time runs again. A call the browser placed itself, which the provider doesn't list, counts for as long as the soft phone reports it, and then until its last report. So an agent whose site was unreachable during such a call stays signed in when the site is back within the idle time.

Another module can do the same for work that no request shows: register an `ISessionActivitySource` (in `Users.Abstractions`). It is asked only once a session would end as idle. Answer from what the server knows, not from what an open page repeats.

When a session ends while a page is open, the page shows **Your session ended.** with a **Sign in** link that opens a new tab. It stops refreshing, keeps what the person typed, and goes on once they signed in again: at once when they come back to it, and within half a minute in a window nobody touches, such as a wallboard. If somebody else signed in meanwhile, it asks to be loaded again instead. An open page also looks once a minute whether its session goes on, more often while it gets no answer, so one that slept or lost the network finds out too. See [the session notice](resources.md#session-notice) to add it to your own pages.

The server closes the session's SignalR connections when it ends, on every hub:

| Hub | What the person sees |
| --- | --- |
| Contact Center and soft phone | The notice. The agent is not offered work until they sign in again. A call that outlasts the whole session's limit keeps its audio, but its controls come back only after signing in. |
| Dispatch, messaging and boards | The notice. The page refreshes itself again after signing in. |
| AI chat and chat interactions | The notice. A message sent after the session ended stays in the box. The chat doesn't go on as a visitor's. |
| Report builder | The notice. Who else has the report open is shown again after signing in. |

A visitor's connection, and one with an access token, has no session of the sign-in cookie and stays open.

Each server knows only its own connections. Signing out, or a changed password, closes those on the server that handles the request at once. Those on another server close when the session would have ended without further activity, or when they next connect. Use sticky sessions, or a short **Idle minutes**, where that matters.

An agent whose session ended by itself keeps their queues and campaigns. They are out of routing as soon as the connections close. Their page then asks about the session, and that request sets them to **Offline** and takes back their soft phone credentials, unless they are still connected on another device. After signing in again they set themselves available in the soft phone and go on in the same queues. Signing out by hand, or a changed password, signs them out of the queues at once.

The policy does not decide who signs in with two factors: Orchard Core does. With its **Two-factor authentication** feature (`OrchardCore.Users.2FA`) and a method such as **Authenticator App** on, open **Settings > Security > User login**, **Two-factor authentication** tab, and require a second factor of every user or of chosen roles (`TwoFactorLoginSettings` and `RoleLoginSettings`). A person it applies to who has no second factor yet is sent to the security page to set one up before going on.

The `Settings` recipe step sets the policy:

```json
{
  "name": "Settings",
  "SessionPolicySettings": {
    "IdleMinutes": 30,
    "AbsoluteHours": 12,
    "PasswordMinLength": 10,
    "PasswordMinUniqueChars": 4,
    "MaxFailedSignIns": 5,
    "LockoutMinutes": 15
  },
  "RoleLoginSettings": {
    "RequireTwoFactorAuthenticationForSpecificRoles": true,
    "Roles": [ "Finance" ]
  }
}
```

`RoleLoginSettings` is Orchard Core's own setting; it is shown here because a recipe usually sets both.

## Access Review

| | |
| --- | --- |
| **Feature Name** | Access Review |
| **Feature ID** | `CrestApps.OrchardCore.Users.AccessReview` |

Gives a reviewer what an access review needs, as the **Access review** data source of the Reports building block: build a report or a data pipeline on it in the Report Builder, export it to CSV, Excel or PDF, or have a subscription e-mail it each quarter. Every data set needs the `ViewAccessReview` permission (security critical, stereotype Administrator); without it the data source does not show. It depends on Orchard Core Users, Roles and Data Pipelines Core.

| Data set | One row per | What it holds |
| --- | --- | --- |
| **Users to review** | User | Enabled, e-mail confirmed, two-factor on, passkeys, external sign-ins, locked out until, failed sign-ins, last sign-in, roles and the source that granted each role |
| **Role permissions** | Role and permission | Each permission a role grants, with its category and whether it is security critical; one row for a role that grants every permission; permissions no feature defines any more are marked unknown |
| **Memberships** | User and scope | The teams, accounts, projects and other records a user belongs to, with their role in each |

It never holds a password hash, a security stamp, an authenticator key or any other token.

### Access review reports

The **Reports: access review reports** recipe (`AccessReviewReportBuilderReports`, in the module's `Recipes` folder) turns on the Access Review and the Report Builder and adds three designed reports, pinned to the admin menu under **Reports** → **Security**: **User Access Review** (`access-review-users`, the **Users to review** data set), **Role Permissions Review** (`access-review-role-permissions`, **Role permissions**) and **Membership Review** (`access-review-memberships`, **Memberships**). The person who runs the recipe owns them, and they read with the owner's access, so run it as someone who holds `ViewAccessReview`. The PSA setup recipe ships the same reports, owned by the super user and shared with the **Security Administrator** role. **Last sign-in** comes from the Audit Trail's sign-in events (turn on Orchard Core's **Users Audit Trail**); without the Audit Trail it stays empty.

With the Access Review and Orchard Core's Audit Trail on, a **Security configuration** Audit Trail category records roles added, changed (with the permissions they grant) and removed, features turned on and off, and each valid save of a group of site settings, as the person who did it. Orchard Core's own Audit Trail features record content and user events only. Settings a recipe or code writes outside the settings editor are not recorded.

A module that owns a kind of membership adds it with `IAccessReviewSource` (Users.Abstractions): `Name` labels the rows, and `ListAsync(userIds)` returns the memberships of one page of users as `AccessReviewMembership` records (user, scope kind, scope id, scope name, role). Teams, Account Members and Projects register theirs. Register a source with `services.AddScoped<IAccessReviewSource, MySource>()` in a startup that runs only with your feature.

## User pictures for other modules

`IUserAvatarProvider` gives the address of a user's picture. The User Avatars feature registers one, and the user search (`IUserSearchService`) fills `UserSearchResult.AvatarUrl` from it, so modules show faces (for example the staff organization chart) without knowing where pictures are kept.

An `IUserAudienceProvider` can also leave users out of a search with `GetExcludedUserIdsAsync`, which only receives the users a search found. Staff uses it for the `StaffUnlinked` audience, so the staff editor offers only accounts that aren't linked to a staff member yet.

## Confirm the password before private pages

`IPasswordConfirmation` (Users.Abstractions) asks the signed-in person for their password before a page shows private data, such as pay. Put `[ConfirmPassword]` (Users.Core) on a controller or an action: until the person confirms, a GET is redirected to **Confirm your password** (`~/Admin/confirm-password`) and back, and a form posted after the confirmation ran out goes back to the page it was posted from. A confirmation is a cookie protected for that user only (`HttpOnly`, `SameSite=Strict`), valid for `Window` (10 minutes); a wrong password counts toward lockout.

```csharp
[Admin]
[ConfirmPassword]
public sealed class MyPayController : Controller
{
    // Every action asks first.
}
```

A display driver that shows private data on a page others can open checks `IsConfirmedAsync(user)` itself and renders a prompt that links to `GetConfirmationUrl(returnUrl)`. A page that must ask every time it is opened, such as a person's own pay, checks `IsJustConfirmedAsync(user)` instead: it is true only on the first page the person opens right after typing their password (a second, one-minute cookie that the check deletes), and every caller in that request gets the same answer. Without the Users feature, `[ConfirmPassword]` refuses the page.
