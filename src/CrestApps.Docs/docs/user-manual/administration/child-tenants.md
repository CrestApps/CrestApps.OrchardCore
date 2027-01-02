---
sidebar_label: Child Tenants
title: Child Tenants
description: Create, open and manage the sites your organization runs for others, and decide who on your team may open each one.
technical_manual:
  - modules/tenant-hierarchy
---

Some organizations run a separate site for each business they look after. A bookkeeping firm, for example, may keep one site per client. In this system your organization's site is the **parent** and each site you run for someone else is a **child tenant**. Use this page to add a child tenant, open it without signing in again, change its features, and choose who on your team may open it.

This video is the whole tour: how a parent adds, opens and manages its clients, decides who may open them, and sees what happened. Each section below also has a short screencast of just that task.

<YouTube video="tenant-hierarchy" title="Video overview of the Tenant Hierarchy: making a parent, adding and opening clients, managing them, access rules, activity and security" />

Your platform administrator may have renamed these words for your organization. A bookkeeping firm might see **Practice**, **Client** and **Clients** instead of *parent*, *child tenant* and *child tenants*. The screens work the same way whatever the words are.

| | |
| --- | --- |
| **Menu** | **Child tenants** → **All child tenants**; **Child tenants** → **Open a child tenant**; **Child tenants** → **Access**; **Child tenants** → **Activity** |
| **Permission** | View child tenants; Create child tenants; Edit, suspend, resume and reload child tenants; Enable and disable features in child tenants; Remove child tenants; Manage who may enter child tenants; Enter child tenants that an access grant covers; View Audit Trail (for **Activity**) |
| **Feature** | Parent Tenant (turned on by your platform administrator), which also turns on Audit Trail |

<AskYourAdmin />

## How it works

- Each child tenant is a complete site of its own, with its own address, users, content and data. Nothing in one child tenant is visible from another.
- Its address is made from a short name you choose and your own address, for example *northwind-traders.your-firm.example.com*.
- People on your team **open** a child tenant from your site. They arrive signed in, with the roles that an access rule gives them there. They never need a password for the child tenant.
- The child tenant's own staff, if it has any, sign in there directly with their own accounts. They cannot see your site or any other child tenant.
- Everything your team does in a child tenant is recorded under their own name, so you can always tell who did what.
- Other organizations on the same platform never see your site or your child tenants, and you never see theirs. See [Kept apart from other organizations](#kept-apart-from-other-organizations).

## See your child tenants

<YouTube video="tenant-hierarchy-operations" title="Video of the client list: the state filter, the sort menu, and fixing a setup that failed" start={50} end={102} />

Open **Child tenants** → **All child tenants**. Each row shows the name, the address, the description and the state:

| State | Meaning |
| --- | --- |
| **Setting up** | The site is being created. The list refreshes on its own and shows **Running** after a few seconds. |
| **Running** | The site is open for business. |
| **Suspended** | Nobody can use the site, including its own staff, until you resume it. The row says who suspended it, when and why. |
| **Removal scheduled** | The site is suspended and is removed when its waiting period ends. You can still restore it. When the row says that its site is on again, your platform administrator turned it on, and it is not removed. |
| **Removing** | The site and its data are being removed. |
| **Setup failed** | The site could not be created. Click **Retry**, or **Discard** to give up on it. Its address becomes free again. When the row says that its site exists, see [Troubleshooting](#troubleshooting). |
| **Changed by platform** | Your platform administrator removed this site or moved it to another organization. Click **Remove from list** to clear it. |

When a child tenant belongs to a record on your site, such as a customer, its row names the record and links to it. A record that you may not see is shown as **Owner not available**.

Your plan sets how many child tenants you may have. When you reach it, **Add child tenant** is greyed out, and pointing at it tells you the limit. Use the search box to find one by name or address, and the **State** and **Sort** menus to narrow and order the list.

## Add a child tenant

<YouTube video="tenant-hierarchy" title="Video of adding a child tenant: typing its name, checking its address, picking what it starts from, and watching it go from Setting up to Running" start={195} end={228} />

1. Open **Child tenants** → **All child tenants** and click **Add child tenant**.
2. Type the **Name** everybody sees, for example *Northwind Traders*.
3. Check the **Address**. It is filled in from the name, and you can change it. Use lowercase letters, digits and hyphens, 3 to 40 characters. The screen tells you at once whether the address is available.
4. Optionally add a **Description**. Only your team sees it, in the list.
5. Under **Start from**, pick what the new site starts with, for example **Blank site**.
6. Click **Create client** (or **Create** with your organization's word).

The list shows the new child tenant as **Setting up**, then **Running**. When it is running, an **Open** button appears.

## Open a child tenant

<YouTube video="tenant-hierarchy" title="Video of opening a child tenant without a password, the building icon that shows where you are, switching to another child tenant and going back" start={227} end={271} />

- Click **Open** next to the child tenant in the list, or
- open **Child tenants** → **Open a child tenant** and pick it from the list.

You arrive in the child tenant's admin, already signed in. Click the building icon in the top bar to see where you are, for example *You are working in Northwind Traders, through Your Firm*, and these choices:

| Choice | What it does |
| --- | --- |
| **Switch child tenant** | Shows your other child tenants so you can jump to another one. |
| **Back to** *your organization* | Returns to your own site. You stay signed in to the child tenant. |
| **Leave this child tenant** | Signs you out of the child tenant and returns to your own site. |

<YouTube video="tenant-hierarchy-operations" title="Video of favorites and signing out of every client" start={142} end={170} />

On the **Open a child tenant** page, click the star next to a child tenant to mark it as a favorite. When you have more than a handful of child tenants, favorites and the ones you opened recently are listed first, and a search box appears. **Sign out of every child tenant** ends every session you have open in your child tenants, on every device.

If a child tenant says **You cannot open this**, you do not have an access rule for it, or it is suspended. Ask the person who manages access in your organization.

:::note[Your session follows your own account]
When you sign out of your own site, are disabled, change your password, or lose your access rule, your open child tenant sessions end too, within a few minutes at most.
:::

## Change a child tenant

<YouTube video="tenant-hierarchy" title="Video of managing a child tenant: its features, suspending and resuming it, removing it, and restoring it while its removal is scheduled" start={270} end={325} />

Open **Child tenants** → **All child tenants**, click **Manage** next to the child tenant, and pick a choice:

| Choice | What it does |
| --- | --- |
| **Edit** | Change the name, the address, the description or the record it [belongs to](#link-a-child-tenant-to-a-customer). If you change the address, the old address stops working at once, so tell the people who use it. |
| **Features** | Turn features of the child tenant on or off. Changing a feature restarts the child tenant, which takes a few seconds. Features that could reach other sites are hidden, and some features are always on. |
| **Site administrator** | Invites the person who runs the site. See [Invite the site's administrator](#invite-the-sites-administrator). |
| **Access** | Rules for this child tenant only. See [Decide who may open child tenants](#decide-who-may-open-child-tenants). |
| **Activity** | Everything that happened to this child tenant, in the Audit Trail. |
| **Reload** | Restarts the child tenant, for example after a change that has not shown up yet. |
| **Suspend** | Closes the child tenant to everybody until you **Resume** it. Its address then shows that the site is not available right now, and links the person who runs it to your site. Tick **It is down for maintenance** to say that it is back soon instead. You can type a reason, which only your team sees, in the list. |
| **Keep suspended** | Only for a child tenant that a workflow suspended. It stays suspended until a person resumes it, also when the workflow would resume it, for example after a payment. |
| **Remove** | Only for a suspended child tenant. See below. |

<YouTube video="tenant-hierarchy-operations" title="Video of suspending and resuming several clients at once" start={102} end={142} />

To change several child tenants at once, tick them in the list and use the bulk action menu: **Suspend**, **Resume**, **Reload** and **Remove** (a child tenant must be suspended before it can be removed).

### Link a child tenant to a customer

You can note which record on your site a child tenant was made for, such as a customer, an account or a contract.

1. Click **Manage** → **Edit** next to the child tenant.
2. Under **Belongs to**, choose the kind of record, then search for the record and pick it. You can pick only records that you may see.
3. Click **Save**.

The page of that customer in the admin then shows the child tenant with its state and address, and workflows can find the child tenant by its customer. Choose **No owner** to take the link away. One customer can have several child tenants.

### Give a child tenant a plan

A plan says which features a child tenant may turn on and how much it may use. Click **Manage** → **Edit** and fill in the **Plan** card:

- **Plan name** is what you call the plan, for example *Starter*.
- **Feature profile** is a list of features your platform administrator made. The child tenant can turn on only the features in it. Leave it at **Every feature that isn't blocked** when the plan doesn't limit features.

A smaller plan turns nothing off by itself. Open **Manage** → **Features** to see which features are on but **Not in the plan**, and turn them off when the people of the site are ready.

When a purchase decides the plan, the card shows it and you can't change it here.

### Limit what a child tenant uses

Click **Manage** → **Limits** next to the child tenant. You see what it uses now, and can set how much it may use, for example 5 staff accounts.

1. Type the limits. Leave one empty for no limit.
2. To limit something that isn't in the list, click **Add another limit** and type its name, such as *Learners* or *PublishedCourses*.
3. Click **Save**.

At a limit nothing is deleted or hidden. The people of the site only can't add more.

To give a site more for a while, click **Raise a limit**, choose the limit, type the higher number, the last day and a reason, and click **Raise the limit**. After that day the earlier limit applies again. **End now** ends it sooner. You can do this for a site that was sold with its plan too.

### Invite the site's administrator

Your team opens a child tenant without a password. The people who run the site need an account of their own there.

1. Click **Manage** → **Site administrator** next to a running child tenant.
2. Type their **Name**, if you like, and their **E-mail**.
3. Click **Send invitation**.

They get an e-mail with a link, choose their own password and are signed in to their site. Nobody on your team sees the password or the link. The link works once, for 7 days.

The page shows whether the invitation was sent and whether it was accepted. Until then you can click **Send again**, also with another address, and the earlier link stops working. Once they accept, the people of the site manage its accounts themselves.

### Let workflows look after child tenants

When **Workflows** is on, a workflow can do some of this work for you. Add these tasks to a workflow, under **Tenant hierarchy**:

| Task | What it does |
| --- | --- |
| **Create Child Tenant** | Adds a child tenant and sets it up. Fill in the name, the address and, if you like, the owner. |
| **Suspend Child Tenant** | Suspends the child tenant you name, or the one of an owner. |
| **Resume Child Tenant** | Resumes it, when a workflow suspended it. |

For example, suspend a client's site when an invoice is overdue, and resume it when the invoice is paid and no other one is overdue. The [example in the module's documentation](../../modules/tenant-hierarchy.md#example-close-a-site-while-an-invoice-is-overdue) shows how. If a workflow runs twice, nothing happens twice.

A task has three outcomes. Connect **Failed** to something that tells your team, such as a notification: the task writes the reason to its result. **Busy** means that the child tenant is being set up, started for the first time or changed right now, so let the workflow wait a minute and try again.

When more than one child tenant of an owner can be changed, the suspend and resume tasks stop and change none, unless you turn on **Suspend every child tenant of the owner** or **Resume every child tenant of the owner**. One whose setup failed or that is being removed does not count.

A child tenant that someone on your team suspended stays suspended, whatever a workflow finds out. So does one that someone removed and then restored. The same goes for child tenants suspended before this was recorded. Turn on **Also resume sites suspended by a person** in the resume task if you want the workflow to resume them too.

The [Activity](#see-what-happened) shows the name of the workflow as the one who made the change.

### Remove a child tenant

1. **Suspend** the child tenant first.
2. Click **Manage** → **Remove**.
3. Type the child tenant's name exactly as it is shown, and click **Remove child tenant**.

If your plan keeps removed child tenants for a number of days, the child tenant shows **Removal scheduled** and you can **Restore** it until the waiting period ends. Otherwise it is removed at once with all its users, content and data, and this cannot be undone.

## Decide who may open child tenants

<YouTube video="tenant-hierarchy" title="Video of the access rules: letting everyone with a role open every child tenant, and adding a rule for one person" start={324} end={367} />

People on your team never get a password for a child tenant. They open it from your site and are signed in to it automatically. **Access rules** decide who may open which child tenants, and which roles they have once they are inside. Someone who matches no rule cannot open a child tenant.

Open **Child tenants** → **Access** for rules that cover every child tenant, or **Manage** → **Access** next to one child tenant for rules that cover only that one. The **Rules** table reads like a sentence: *Who in your organization*, *Can open*, *Roles inside the child tenant*. A child tenant's page also lists the rules for every child tenant, because they apply there too.

To add a rule:

1. Under **Who in** *your organization*, choose **Everyone with a role**, then pick the role from your own site, for example *Bookkeeper*. Or choose **One person**, click **Select a person** and search for them.
2. Under **Their roles inside the child tenant**, tick the roles they get there, for example *Editor*. These decide what they can see and do once they open it. A role that does not exist in a child tenant is ignored there.
3. Click **Add rule**.

When someone matches several rules, they get every role of every rule. To take access away, click **Remove** next to a rule. Open sessions that depend on it end at their next check, within a few minutes.

:::tip
Give access through roles rather than one user at a time. When someone joins or leaves the team, changing their role on your own site updates their access to every child tenant at once.
:::

## See what happened

<YouTube video="tenant-hierarchy" title="Video of the activity in the Audit Trail: the tenant hierarchy events, who did each one, and the details of an event" start={366} end={398} />

Everything that happens to your child tenants is recorded in the **Audit trail**, under the **Tenant hierarchy** category. Open **Child tenants** → **Activity** for the whole history, or **Manage** → **Activity** for one child tenant. Each line shows what happened, when, who did it, and which child tenant, with details such as the roles someone received, how they signed in, why a session ended and the network address it came from. Click **Details** for the full event.

The Audit Trail keeps events for as long as its settings say, under **Settings** → **Audit trail**. There you can also turn single events off.

## Kept apart from other organizations

Your platform may host many organizations, each with its own child tenants. They are kept apart from yours in every direction:

- Your lists, searches, tenant switcher and Audit Trail show only your own child tenants. Another organization's child tenants never appear, even when you search for their name or address.
- Nobody in your organization can open, change, suspend or remove another organization's child tenant, and nobody there can do it to yours. A link to another organization's child tenant gives the same **You cannot open this** page as one that does not exist.
- Being signed in to your own site does not sign you in anywhere else. Another organization's site, and its child tenants, ask for their own sign-in, and your account does not exist there.
- Access rules only ever cover your own child tenants, and only your own team.
- A child tenant cannot see or reach your site, the other child tenants, or any other organization.

## Troubleshooting

| What you see | Why, and what to do |
| --- | --- |
| **Add child tenant** is greyed out | You reached the number of child tenants your plan allows. Point at the button to see the limit, and ask your platform administrator to raise it, or remove a child tenant you no longer need. |
| **This address is already in use** or **This address is reserved** | Another of your child tenants uses the address, or it is kept for the system. Pick another one. |
| **Setup failed** | The site could not be created. Click **Retry**. If it fails again, click **Discard** and tell your platform administrator. |
| **Setup failed**, but there is no **Retry** or **Discard** | The site exists and may hold data, so it is not deleted that way. Click **Manage** → **Suspend**, then **Manage** → **Resume** to finish the setup. To delete the site, suspend it and click **Manage** → **Remove**. |
| **The child tenant is being set up, changed or removed right now** | Someone else, or a workflow, is changing the same child tenant. Try again in a moment. |
| A paid client's site stays suspended | Someone on your team suspended it, or keeps it suspended. The list says who and why. Click **Manage** → **Resume** when it may open again. |
| **You cannot open this** | You have no access rule for the child tenant, it is suspended, or it is not one of yours. Ask the person who manages access in your organization. |
| **Two-factor sign-in required** | Your organization requires it before you open a child tenant. Sign out of your own site, and sign in again with two-factor authentication. |
| You are signed out of a child tenant | Your session ended: you were idle too long, it reached its maximum length, you signed out of your own site, or your access rule changed. Open the child tenant again from your site. |
| A child tenant's address shows **This site is not available right now** or **This site is not available** | The child tenant is suspended, or was removed. Resume or restore it, or check the address. |
| **Changed by platform** | Your platform administrator moved the child tenant to another organization, or made it an ordinary tenant. Click **Remove from list** to clear it. |
