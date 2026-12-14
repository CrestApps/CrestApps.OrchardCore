---
sidebar_label: Staff
title: Staff
description: "One record for the people who work for the business: the staff member with or without a user account, employment details, the reporting line, dated team memberships, capabilities other modules register, the staff directory and picker, manager scoping, time zones, employment history, lifecycle observers, badges and PINs, pay rates, the Staff role, reports, workflow events, AI tools, recipes, and how Workforce, Contact Center, field service, Scheduling, Point of Sale and Accounts build on it."
---

The **Staff** module keeps one record for every person who works for the business: an employee, a contractor or a crew member, with or without a user account. Other modules build on it instead of keeping their own people records. Workforce schedules staff members, Contact Center agents and Point of Sale cashiers are staff members, Dispatch sends staff members to jobs, Scheduling books them, and Accounts names the staff who look after each account. Each of those modules adds its own card to the staff editor and its own capability to the record.

<YouTube video="staff" title="Video overview of Staff" />

The video walks through the staff directory, adding a staff member, linking a user account, the staff profile, capabilities, and the settings and permissions.

| Feature ID | Name | Depends on |
| --- | --- | --- |
| `CrestApps.OrchardCore.Staff` | Staff | CrestApps Users, Roles |
| `CrestApps.OrchardCore.Staff.Compensation` | Staff Compensation | Staff |
| `CrestApps.OrchardCore.Staff.Badges` | Staff Badges | Staff |
| `CrestApps.OrchardCore.Staff.OrgChart` | Staff Organization Chart | Staff, CrestApps Resources |

Projects: `CrestApps.OrchardCore.Staff.Abstractions` (the `StaffMember` model and the contracts other modules use), `CrestApps.OrchardCore.Staff.Core` (the store, indexes and services), `CrestApps.OrchardCore.Staff` (the module).

## Users and staff members

A **user** is a sign-in account: a user name, a password and roles. Customers, partners and administrators are users too. A **staff member** is the employment record of someone who works for the business: job title, manager, teams, dates, pay and capabilities. A staff member can be linked to one user account, or to none at all, for people who are scheduled, sent to jobs or paid but never sign in.

The name and email have a single owner. For a linked staff member the user account owns them. The staff editor shows them as text with a **Change them on the user account** link instead of boxes, and the staff record keeps only a copy that stays in step with the account. Picking a user on a new staff record swaps the boxes for the account's name at once. A *team member* is something else: a staff member's dated row in a team.

A user account belongs to one staff member at most. The editor's user picker offers only accounts that aren't linked yet (the `StaffUnlinked` user audience), and saving refuses an account another staff member has. Once saved, the link is fixed: the editor shows the account as text, and changing or removing it is refused however the record is saved (editor, recipe or code), so pay, history and badges never move from one person to another. A staff member saved without an account can be linked once later. For another account, add a new staff member.

## The staff member

<YouTube video="staff-employment-pay-and-badges" title="Video of the employment details, leave, pay and badge of a staff member" />

| Field | Notes |
| --- | --- |
| `UserId` | The linked Orchard user, optional and unique. Kiosk-only and seasonal people have none. |
| `DisplayName`, `Email` | For a linked person, taken from the user (its display name, else its user name) every time the record is saved, and when the user changes. Other modules read them here and never copy them. |
| `Phone`, `EmployeeNumber`, `ExternalId` | The employee number is unique and doubles as the badge number. `ExternalId` is the id in an HR or payroll system. |
| `JobTitle`, `EmploymentType`, `Status` | `EmploymentType` is `FullTime`, `PartTime`, `Seasonal`, `Temporary`, `Contractor` or `Subcontractor`; `Status` is `Active`, `OnLeave`, `Suspended` or `Terminated`. |
| `HireDate`, `SeniorityDate`, `TerminationDate`, `DateOfBirth` | Pure dates. The date of birth is sensitive: only people with **View sensitive staff data** see it. A person whose last working day has passed is terminated by the hourly upkeep task. |
| `ManagerId` | The staff member the person reports to. A manager that doesn't exist, the person themselves, or a manager who reports to the person is refused. |
| `PrimaryTeamId`, `TeamMemberships` | Dated memberships (`TeamId`, `Role` of `Member`/`Lead`/`Scheduler`/`Manager`, `EffectiveFrom`, `EffectiveTo`) in the shared [Teams](./teams.md). The first membership is the main team. |
| `TimeZoneId`, `HomeBase`, `WorkLocation` | The home base is geocoded through [Geo](./geo.md) when it is on. |
| `ContractedHoursPerWeek` | The hours of the person's contract. |
| `Capabilities` | The kinds of work the person does, as registered by other modules (see [Extension points](#extension-points)). |
| `Properties` | Other modules' data on the person, such as Workforce's scheduling hours (`WorkforceStaffSettings`), pay rates (`StaffPayRates`) and the badge PIN (`StaffBadge`). |

Each staff member is a YesSql document in the `Staff` collection, with `StaffMemberIndex`, `StaffTeamMembershipIndex` (one row per membership, dates as `yyyyMMdd` numbers) and `StaffCapabilityIndex`. Every change to the job title, status, employment type, manager, teams, work location or last day adds a `StaffHistoryEntry` (who, when, from, to) to an append-only log, shown on the staff editor and in the Staff reports.

## Admin screens

**Staff** → **All Staff** lists staff members on Orchard Core's admin list, with a search and filters for team (while Teams is on), status and capability. People who may see all staff see everyone; a manager, including one who manages staff through another module (a Workforce team manager with **Manage workers**), sees the staff of the teams they manage, else their reports. Workforce has no worker list of its own: workers are staff members. The editor is built by display drivers, one shape per card, so modules and themes can add, move, replace or hide any of them:

| Card | Shape | Comes from |
| --- | --- | --- |
| Person, Employment | `StaffMemberPerson_Edit`, `StaffMemberEmployment_Edit` | Staff |
| Place of Work | `StaffMemberPlace_Edit` | Staff, when **Settings** → **Staff** → **Show where each person works** is on, a module needs it (Dispatch), or the person already has a work location, home base or time zone |
| Teams | `StaffTeams_Edit` | Teams, while it is on |
| Capabilities | `StaffMemberCapabilities_Edit` | Staff, listing what other modules register |
| Pay, Badge | `StaffMemberPay_Edit`, `StaffMemberBadge_Edit` | the Staff Compensation and Staff Badges features |
| Skills | `StaffMemberSkills_Edit` | Skills |
| Phone | `PhoneStaff_Edit` | Telephony (the person's extension) |
| Agent | `AgentStaff_Edit` | Contact Center |
| Workforce shifts | `WorkforceStaffFields_Edit` | Workforce (hours, availability and shift rules) |
| Preferred technicians, fleet driver | `WorkOrderTechnicians_Edit`, `AssetFleetDriver_Edit` | Work Orders and Assets, on their own editors |

**Pay (Staff Compensation).** `StaffPayRates` holds the pay basis (`StaffPayBasis`: `Hourly` or `Salary`; the older `PerUnit` is still read and is paid as hourly), dated hourly rates (`StaffPayRate`, optionally for one kind of work; `RateOn(date, activityCodeId)`), dated yearly salaries (`StaffSalary`; `SalaryOn(date)` falls back to the older undated `AnnualSalary`), the loaded cost of an hour (`CostOn(date)`), and the commission on sales (`CommissionRate`, a percent; Orders pays it through Payroll). The **Pay** card, under `ManageStaffPay`, is the only editor: a **Pay type** (Hourly or Salary) decides whether it shows the rate rows or the salary rows. There is no currency on it: payroll pays in the employer's currency (the Company page; **Settings** → **Payroll** gives new employers a default), so the amounts are in that currency. The old `Currency` property stays on `StaffPayRates` for records and recipes that carry it, and nothing reads it. Rates and salaries stay dated rows, the usual way payroll keeps compensation history (a raise from a day on, back pay, and pay statements that keep the rate they were paid at): the card lists the saved rows newest first, a person with none starts with one empty row, and **Add New Rate** / **Add New Salary** add another. The **For work** column (a rate for one kind of work) shows only when Workforce is on or a rate already has one. Amounts are typed and shown with the invariant culture (a dot for decimals). Every change writes a `Pay` entry to the staff history (`StaffHistoryFields.Pay`) with the pay on one line; its values are shown only to people who manage staff pay, and the **Staff history** data set leaves pay entries out for other readers.

<YouTube video="staff-employment-pay-and-badges" title="Video of the Pay card" start={180} end={258} />

<YouTube video="staff-employment-pay-and-badges" title="Video of the Badge and PIN card" start={258} end={290} />

**Staff** → **My Profile** shows a person their own record and a **My work** list that other modules fill through `IStaffHomeLinkProvider`. A user linked to a staff member who is not terminated and holds **View one's own staff profile** may open the admin to reach these pages (`StaffAdminAccessAuthorizationHandler`); each page still checks its own permission. **Staff** → **Organization Chart** (Staff Organization Chart feature) draws the reporting line as a chart you can zoom, pan, expand and collapse, with each person's picture (from the User Avatars feature, else their initials), job title and main team, using [d3-org-chart](https://github.com/bumbeishvili/org-chart). **Settings** → **Staff** turns on **Offer only staff where people are assigned work** and **Show where each person works** (the Place of Work card, off by default).

**Optional editor fields.** A field only some businesses need stays out of the way until a module that reads it asks for it, through `StaffEditorOptions` (`services.Configure<StaffEditorOptions>(...)`): Dispatch sets `ShowPlaceOfWork` (technicians start from their home base), and Workforce sets `ShowSchedulingFields` (seniority date and contracted hours a week, which the scheduler and accruals read) and `ShowRatesByKindOfWork`. A person who already has a value keeps the field, and a field that wasn't shown is never cleared on save.

### Capabilities

<YouTube video="staff" title="Video of capabilities" start={295} end={347} />

Capabilities put people in pools: who the dispatch board offers, who can take calls, who can be booked, who runs a register. **Staff** → **Capabilities** (people with **Manage staff**) lists them on an admin list with a client-side search (name, technical name and description):

- **Built in** ones are seeded by the modules whose code relies on them. Admins change their label, description and order, or turn them off (**Offered**); **Reset to defaults** drops those changes. They can't be deleted or renamed.
- **Custom** ones are added by admins (**Add Capability**) with a technical name (letters, digits, dots, dashes, underscores; fixed once saved), a name, a description and a position, and can be deleted. Staff members who had a deleted one keep it until they are saved again.

A capability that is turned off isn't offered in the editor, filters, pickers or settings; staff members who have it keep it. `IStaffCapabilityService` lists the capabilities as they apply (`ListAsync`, `FindAsync`), saves (`SaveAsync`) and deletes or resets (`DeleteAsync`); the admin's records are kept in one document, `StaffCapabilitiesDocument`, and travel in the Staff recipe and deployment steps (`Capabilities`). `StaffQuery.Capabilities` finds staff with any of several, and the staff picker's `capability` argument takes several, comma-separated.

How good someone is at something belongs in [Skills](./skills.md), which Dispatch and scheduling match on; capabilities only decide the pools. The two work together and never duplicate each other:

| | Capability (Staff) | Skill (Skills) |
| --- | --- | --- |
| Question | Which pool is the person in? | How good is the person at something? |
| Value | Yes or no, on `StaffMember.Capabilities` | A proficiency from 1 to 5 with effective dates, optionally needing a valid certification |
| Set by | Admins, or code (`IStaffAccountService.EnsureAsync` gives agents, cashiers and bookable people theirs) | Admins and `ISkillAssignmentService` |
| Read by | `StaffQuery.Capabilities`, the `StaffPicker`'s `capability`, settings that name a pool | `SkillRequirement` with `HoldsAllAsync`, Contact Center routing, scheduling, team assignment |
| Owner | Staff (no extra feature) | The optional Skills feature |

A module that needs "who may be offered for this work" registers a capability with `AddStaffCapability`; one that needs "who is good enough" asks for a `SkillRequirement`. Both pages say so in a hint at the top.

### The staff profile

<YouTube video="staff" title="Video of the staff profile" start={241} end={295} />

Choosing a person in the list opens their profile (**Staff** → **All Staff** → *a name*, `staff/profile/{id}`), the hub of everything about them, like an account's page. A header shows their picture or initials, name, job title, main team, status and user account, with **Edit Staff Member** for those who manage them. Down the side are the sections modules add; the selected one is kept in the address's hash (`#staff-teams`).

| Section | From |
| --- | --- |
| Overview (employment, reporting line) | Staff |
| Teams | Teams |
| Skills (skills and certificates, with **Add a certificate**) | Staff's Skills integration |
| Work (shift rules, Time clock, Timesheets, Time off) | Workforce |
| Pay | Staff Compensation (later Payroll) |
| Employment history | Staff |

A module adds to the profile with a display driver on `StaffMember` for the `StaffProfileSections.DisplayType` (`DetailAdmin`) display type, placed with `StaffProfileSections.Location(section, position)`, and registers a section of its own with `services.AddPageSection(StaffProfileSections.PageName, name, title, icon, position)`. The page uses the shared page sections of the Resources module (`PageSectionsOptions`, the `PageSections` shape), the same as the account page.

The profile opens for people who may see all staff, for those who manage the person, and for the person themselves. The user editor's **Staff** card only makes a user a staff member, or links to their profile: the employment details live on the profile.

### Teams are optional

Staff doesn't need the Teams module. When Teams is on, it sets `StaffOptions.UsesTeams` and adds the Teams card, and Staff then uses team memberships for manager scoping (managers and schedulers of a team manage its members), the main team's time zone, the team filter, report columns and recipes. While Teams is off, Staff leaves team data alone.

The user editor gets a **Staff** card that makes the person a staff member, or edits their record in place, for anyone who may manage them.

## Services

| Contract | What it does |
| --- | --- |
| `IStaffMemberManager` | `ICatalogManager<StaffMember>` plus `FindByUserIdAsync`, `FindByEmployeeNumberAsync`, `GetByUserIdsAsync`, `SearchAsync(StaffQuery, skip, take)` (text, team with its sub-teams, teams, status, has a user, capability, manager, ids), `ListByTeamAsync`, `ListByTeamInRangeAsync` and `ListDirectReportsAsync`. |
| `IStaffDirectory` | The read side other modules use: `IsStaffAsync(userId)`, `FindByUserIdAsync`, `GetAsync(ids)`, `GetNamesAsync(ids)`, `GetNamesByUserIdAsync(userIds)`, `SearchAsync(text, capability, requireUser, take)` for pickers (working staff only), and `GetCapabilities()`. Answers are cached for the request. |
| `IStaffHierarchy` | `GetManagerChainAsync`, `GetReportsAsync(includeIndirect)` and `ManagesAsync`, from one index read per request. |
| `IStaffScopeService` | Which staff a signed-in person may manage: everyone with **Manage staff** (or a module permission registered with `AddStaffScopePermissions`, such as **Manage the whole workforce**); with **Manage the staff you manage** (or **Manage workers**), their direct and indirect reports and the members of the teams where they are a `Manager` or `Scheduler`, with sub-teams. |
| `IStaffTimeZoneResolver` | A person's zone: their own, else their main team's or its parents', else the site's (`GetTimeZoneIdAsync`); `FindTimeZoneIdAsync` stops before the site's, for modules with a fallback of their own, as Dispatch has. |
| `IStaffAccountService` | `EnsureAsync(userId, name, capabilities, defaults)`: makes sure the person doing a module's work is a staff member, as Contact Center does for agents, Point of Sale for cashiers and Scheduling for bookable people. |
| `IStaffBadgeService` | Sets, clears and checks the PIN used with the employee number at kiosks and registers (PBKDF2, a badge locks for 15 minutes after five wrong PINs). The Workforce time clock signs people in through it. |
| `IStaffHistoryService` | Lists a person's employment history, newest first. |

Register the services with `services.AddStaffCore()`; it is safe to repeat. `AddStaffSkillLinks()` makes a staff member and their user one skill holder when Skills is on.

## Extension points

| Contract or helper | Use it for |
| --- | --- |
| `DisplayDriver<StaffMember>` | Adding a card to the staff editor (Workforce scheduling, Contact Center agent, Telephony phone, Skills, Pay, Badge). |
| `AddStaffCapability(name, displayName, description, position)` | Seeding a built-in capability a module's code relies on: Contact Center seeds `Agent`, Dispatch `Technician`, Scheduling `Bookable`, Point of Sale `Cashier`. Admins can relabel, reorder or turn it off under **Staff** → **Capabilities**, but not delete or rename it. Screens read capabilities through `IStaffCapabilityService`, never the code registrations. |
| `IStaffLifecycleObserver` (`AddStaffLifecycleObserver`) | Reacting after a person is saved: `StaffChangedContext` tells whether they were just created, `Activated`, `Terminated`, whether the manager, user or teams changed. On termination, Workforce removes their future shifts, Dispatch unassigns their future visits, Contact Center signs them out and Telephony frees their extension. |
| `IStaffHomeLinkProvider` (`AddStaffHomeLinkProvider`) | Adding links to the **My work** list of **My Profile**. Register it in the startup of the feature that owns the pages, so a link never points at a page that is off: the Workforce Portal feature adds My Work and the schedule, Time Tracker adds My time, Payroll's My Pay adds My pay. |
| `AddStaffScopePermissions(manageEveryone, manageOwn)` | Letting holders of another module's permissions manage staff. |
| `ICatalogEntryHandler<StaffMember>` | The manager's lifecycle, such as Workforce writing its settings back before a save. |
| Index providers on `StaffMember` | Querying a module's own data on staff, in the `Staff` collection. |

## People pickers

<YouTube video="staff" title="Video of the Staff settings and permissions" start={347} end={389} />

The `StaffPicker` view component picks working staff (`capability` narrows to a kind of work, `valueType = "userId"` stores user ids, `multiple` picks several). Work orders pick their preferred and excluded technicians with it, fleet vehicles their default driver, Scheduling the person behind a staff resource, and accounts their account team.

Pickers that store users ask Users for the `Staff` audience (`UserSearchQuery.Audience`, the `audience` argument of the `UserPicker` view component and the user search endpoint): activity assignees, lead and opportunity owners, bulk assignment, phone extensions and lines, time entries and certificates. Until **Offer only staff where people are assigned work** is on, the audience isn't limited, so a site keeps offering every user while its staff are set up.

## The Staff role

Working staff with a user account are put in a role named **Staff** (created with no permissions) through `IRoleGrantService`, and taken out when they stop working or the account is unlinked. The role gets **View one's own staff profile**; give it only what every member of staff needs. The hourly upkeep task puts in the role anyone who was saved before the role existed.

## Other modules on Staff

- **Workforce** schedules staff members. Its hours and availability live in `WorkforceStaffSettings` on the staff member (`staff.MaxHoursPerWeek` and the like are C# extension properties), the people it schedules are staff members (there is no separate Workers list: **Staff** → **All Staff** is the list), and payroll export reads `StaffPayRates`.
- **Contact Center** makes every new agent a staff member with the `Agent` capability (after the request, off the sign-in path), shows an agent card on the staff editor and signs out people who leave. Workforce for Contact Center gives agents their staff record through `IStaffAccountService`.
- **Dispatch** reads technicians, home bases and time zones from Staff, adds a **Technician** name and **Labor cost** (hours at each person's cost of an hour) to the Visits report data set, and unassigns the future visits of people who leave.
- **Scheduling** picks the person behind a staff resource among staff and fills an empty name or time zone from their record.
- **Point of Sale** makes the person who opens a register a staff member with the `Cashier` capability.
- **Accounts** adds the **Account Team** feature: an owner and an account team picked from staff, shown on the account page.
- **Skills** reads the old `Worker` subject kind as `Staff`; a staff member and their user hold skills together.
- **Teams** gets its members from Staff, people without a user account included (`TeamMember.StaffMemberId`).

## Reports, workflows and AI

<YouTube video="staff-reports-workflows-and-deployment" title="Video of Staff, Teams and Skills in reports, workflows, AI tools and deployment" />

Find them in the admin: the data sets in **Reports** → **Report Builder** (add a data source to a report and pick the **Staff** data source), the events in the **Activities** list of a workflow's designer (**Design** → **Workflows**), and the tools under **Agents & Tools** on the **Capabilities** tab of an AI profile.

With Data Pipelines on, the **Staff** report data source offers **Staff members** (one row per person: job, main team, manager, employment, status, capabilities, dates) and **Staff history** (one row per change), for headcount, hires, departures and turnover. With Workflows on, **Staff Member Hired**, **Staff Member Left** and **Staff Manager Changed** start workflows with the person's id, user, name, job, manager and team. With AI on, **Find Staff** (`staffFind`) filters as the Staff list does (status, team, capability, id, paging) and shows a manager only their people, **Get Staff Reporting Line** (`staffReportingLine`) gives the user's own line or a person's they may see, **Get Staff Org Chart** (`getStaffOrgChart`, Organization Chart feature) returns the reporting tree, and **Set Staff Pay** (`setStaffPay`, Compensation feature) changes pay as the Pay card does: it needs Manage staff pay rates, the person in the caller's staff scope and a password confirmed within the last minutes, asks for approval, and changes a person's own pay only when every `IStaffOwnPayPolicy` allows it (Payroll's **Allow changing own pay**).

<YouTube video="staff-and-skills-ai-agents" title="Video of asking the Staff Agent about people, teams and capabilities" start={130} end={195} />

With the Orchard Core AI Agent feature on, the **Staff Agent** (`staff-agent`) holds those tools (the org chart and pay tools when their features are on) and seven more in the **Staff** group: Get Staff Member, Save Staff Member, Terminate Staff Member, Delete Staff Member, List Staff Capabilities, Save Staff Capability and Delete Staff Capability; it also has the Teams tool and the record tools. Tick it on the **Capabilities** tab of an AI profile and the profile has them all. The tools check the person who asks: someone with **View staff** but not **Manage staff** gets answers, and a request to change a record is refused, as on the admin page. The tools that end or delete (Terminate Staff Member, Delete Staff Member and Delete Staff Capability) ask the person to **Allow this action?** first, and the agent needs the employee number or e-mail of the person to end, since a name alone only lists who matches. The permission **Access AI agent - Staff Agent** lets the people of a role use the agent; **Access any AI agent** implies it. The Staff history data set prints the status, employment type and similar values as their stored names (such as `FullTime`).

## User audience rules

With User Audiences on, Staff adds two rules to the audience editor, about active staff members who have a user account: **Hired at least some days ago** (type the number in **Days since hire**) and **Employment type** (Full time, Part time, Seasonal, Temporary, Contractor or Subcontractor). A staff member without an account is never in an audience.

<YouTube video="staff-user-audiences" title="Video of the audience rules that Staff adds" start={183} end={237} />

## Recipes and deployment

<YouTube video="staff-reports-workflows-and-deployment" title="Video of the Teams, Staff and Skills deployment steps" start={336} end={386} />

In a deployment plan, the **People setup** group offers the **Teams**, **Staff** and **Skills and certifications** steps. Teams exports the team tree. Staff has **Include sensitive data** (dates of birth, off by default). Skills and certifications has **Include the skills people hold** and **Include the certificates people hold**.

The `Staff` recipe step creates or updates staff members, matched by id, then employee number, then user (by `userName`); teams are given by name and the manager by id or `managerEmployeeNumber`, in any order. `pay`, when given, replaces the person's pay (`StaffPayRates`, such as `{ "payBasis": "Salary", "currency": "USD", "salaries": [ { "effectiveFrom": "2026-01-01", "annualAmount": 78000 } ] }`); the deployment step never writes it. The **Staff** deployment step exports every staff member with their teams by name and their user by user name, and leaves out the date of birth unless **Include sensitive data** is ticked. The `StaffSettings` site settings travel in Orchard Core's `Settings` step.

## Upgrading from Workforce workers

Workforce used to keep its own `WorkerProfile` records. The Workforce migration moves each worker into the `Staff` collection as a staff member with the **same id**, so every stored worker id (punches, timesheets, shifts, time off, visits, territories, skills) still points at the same person. Workforce's hours and availability move to `WorkforceStaffSettings`, pay rates to `StaffPayRates`, the kiosk PIN to `StaffBadge`, and the manager worker id becomes the manager. A site that ran Workforce before Staff existed gets the Staff feature turned on first; the move runs at the next start. The old worker index tables are left in place, empty.

## Private pay cards

Pay cards on a profile ask for the viewer's password first (`StaffPayPrivacy`, Staff.Core, over the Users module's `IPasswordConfirmation`). A module's pay card calls `StaffPayPrivacy.DecideAsync(httpContext)`: `Show` renders the card, `Prompt` renders the `StaffPayConfirmation` shape (with `ConfirmUrl`) in its place, and `Hide` renders nothing, so a profile shows one prompt however many pay cards it has. The Staff **Pay** card and Payroll's cards (the **Payroll** card, and **My pay** on the person's own profile) use it.
