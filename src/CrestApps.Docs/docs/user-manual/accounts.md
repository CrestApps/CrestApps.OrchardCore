---
sidebar_label: Accounts
sidebar_position: 10
title: Accounts
description: Keep the businesses and households you work with as accounts, put their contacts in them, and see everything an account holds on one page.
technical_manual:
  - modules/accounts
---

An **account** is a business or household you work with. Its contacts belong to it, and so can its deals, orders,
equipment and work orders, depending on the features your site uses. Each business is kept once, as one account, and
every part of the site uses that same account.

<YouTube video="accounts" title="Video overview of accounts: finding and creating them, putting contacts in them, the account page, its members and locations, and moving them" />

## Finding your accounts

Open **Accounts** in the admin menu to list them. On a site with the CRM, the list is under
**Interaction center** → **Accounts** instead.

Search the list by name, and open an account with **List items** to see its page.

## Creating an account

<YouTube video="accounts" title="Video of finding and creating an account" start={97} end={144} />

1. Open the accounts list and select **New Account**.
2. Type the account's name.
3. Select **Publish**.

## Putting a contact in an account

<YouTube video="accounts" title="Video of putting a contact in an account with the Account picker" start={144} end={184} />

Open the contact and pick the account in its **Account** field, then save. To move the contact to another account,
pick that one instead. To take it out of every account, clear the field.

You can also create the contact from the account's page. It is then already in the account.

## The account's page

<YouTube video="accounts" title="Video of the account's page and its sections" start={184} end={274} />

The account's page brings together everything that belongs to the account. Its sections are listed down the left;
click one to see it on the right. On a phone, pick the section from the list at the top. Which sections you see
depends on the features your site uses and what you're allowed to see:

| Section | What it shows |
| --- | --- |
| **Overview** | The people who sign in for the account and its locations. |
| **Contacts** | Its contacts, with their email and phone. **New** adds a contact to the account. |
| **Opportunities** | Its deals, open ones first, with their stage, amount and close date. |
| **Leads** | The leads that became its contacts. |
| **Activities** | How many calls, messages and tasks with its contacts are scheduled and done. **List activities** shows them all. |
| **Orders** | The orders placed for it. |
| **Business buying** | When it buys as a business: its payment terms, what it owes and its buyers. |
| **Invoices** | With Invoicing on: what the account owes and is overdue on, its latest invoices, and **New invoice** to bill it. |
| **All records** | Everything the account holds. |

**Edit Account**, **New** (to add a record to the account) and **List activities** are at the top of every section.
The address in your browser names the section you're on, so you can bookmark it or send it to a colleague.

If **All records** says *Please specify at least one contained content type*, no type has been set up to sit in
accounts yet. Turning on a feature that uses accounts, such as the CRM, sets this up for you.

The account's editor has tabs too: the account's name first, then **Members**, **Locations** and **Business**.

## The people who sign in for an account

With **Account members** on, the account a person signs in for is set on that person's user page:

1. Open **Access control** → **Users** and edit the person, or select **Add user** to create them.
2. On the **Account membership** card, pick the **Account**: start typing its name to find it.
3. Choose a **Role**: a **Member** acts for the account in what they do themselves, and an **Admin** also manages it for the others, such as approving their orders.
4. Save the user.

A person is a member of one account only: picking another account moves them to it, and choosing **No account.** takes them out of their account. When a member's email is the email of one of the account's contacts, the member is linked to that contact.

The account's editor lists its members on its **Members** tab, with their e-mail, role and contact; select a name to open that person's user page. The tab has nothing to fill in.

You need **Manage the users who sign in for accounts** to see the card and the tab, and you can only add people to, or take them out of, accounts you may edit.

Your site may put every admin of an account in a role of its own, so the site's settings treat them apart, such as requiring them to sign in with a second factor. Your administrator names that role in the site's configuration; a site set up with the Professional Services recipe uses its **Portal Administrator** role. You don't add people to it yourself: a person is put in it when they become an admin of an account, and taken out when they no longer are.

## Inviting people to an account

<YouTube video="account-invitations" title="Video of inviting people to an account and accepting an invitation" />

With **Account members** on, the members of an account see **Account members** in the account menu on the storefront. It lists the account's members, by user name and e-mail address, and the **Admin** badge marks the admins. A member who is not an admin sees this list and nothing else.

An admin of the account can invite people there, without asking you:

1. Under **Invite a person**, enter their **E-mail**, choose the **Role** (**Member** or **Admin**) and, if you like, a **Message**. The e-mail address must be the one the person signs in with.
2. Select **Send the invitation**. The person gets an e-mail with a link, which shows your message. The link works for 14 days. The page confirms that the person is invited, and lists the invitation even when the e-mail could not be sent.

**Waiting invitations** lists the invitations not accepted yet, with each role. **Take back** cancels one, so its link stops working. Inviting the same address again replaces the earlier invitation. An invitation that is not accepted in time expires. A person can send up to 30 invitations an hour.

An admin also manages the members in the list: choose **Member** or **Admin** next to a person and select **Change role**, or select **Remove** to take them out of the account. The account always keeps an admin, so make someone else an admin before the last one steps down or leaves.

### Accepting an invitation

<YouTube video="account-invitations" title="Video of accepting an invitation to an account" start={188} end={239} />

The person opens the link in the e-mail. The page names the account they are invited to.

1. They select **Sign in to accept**, and sign in, or create an account, with the e-mail address the invitation was sent to.
2. If their e-mail address is not confirmed yet, the page asks them to confirm it first, and can send the confirmation e-mail again.
3. They select **Accept the invitation**. They are now a member of the account, with the role the invitation gave.

The person must sign in with the address the invitation was sent to: signing in with another address is refused. A person is a member of one account only, so someone who already belongs to another account cannot accept. A link that was accepted, taken back or has expired says so; ask the account for a new one.

### Inviting from a workflow

With Workflows on, the category **Accounts** of the workflow editor has the task **Invite to Account**, which takes the **Account ID**, the **E-mail** and the **Role**, and leaves through **Done** when the invitation is made and through **Failed** when it is refused. Two events start a workflow: **Account Invitation Sent** and **Account Invitation Accepted**. Use the second to greet a member who has just joined.

## An account's payment methods

With **Checkout** on, each admin of an account sees **Account payment methods** in the account menu on the storefront. An invoice billed to the account and charged automatically is charged to the account's default payment method, so nobody has to pay it by hand.

1. Select **Account payment methods** in the account menu. The page is titled with the account's name.
2. Select **Add a payment method**. When your site offers more than one way to keep one, choose the **Payment provider** first. With Stripe, you enter the card on Stripe's own page, and nothing is charged; Stripe then brings you back.
3. The first payment method becomes the account's **Default**. Select **Make default** on another one to charge that one instead, or **Remove** to stop using it. Both also apply to invoices already waiting to be charged.

Each payment method shows when it expires, when and by whom it was added, and when it was last charged. A member who is not an admin of the account does not see the page.

A payment method belongs to the account, not to the person who added it. It is still charged after that person leaves the account. When someone who added a card leaves, check the list and select **Remove** if the card should not be used anymore.

If the account has no payment method that can be charged, its invoices are sent to it to pay. The card of the person who placed the order is never used instead.

:::note[For administrators]

People need the **Manage the saved payment methods of the parties you pay for** permission. A site that turns on **Checkout** now gives it to everyone who signs in. A site that already used **Checkout** doesn't get it by updating: open **Access control** → **Roles**, edit **Authenticated**, tick the permission and save. Until then no account admin sees **Account payment methods**.

:::

## An account's locations

<YouTube video="accounts" title="Video of an account's locations and its account team" start={326} end={382} />

With **Account Locations** on, an account's editor has a **Locations** card for the places the account has, such as
its head office or its warehouses. Give each a name and its address, in the same address form as the rest of the site:
choose the country first and the form asks for what that country's addresses need. Save to add another; clear a
location's fields to remove it.

## Moving accounts to another site

<YouTube video="accounts" title="Video of importing, moving and deleting accounts" start={382} end={440} />

To copy accounts to another site, add the **Accounts** step to a deployment plan under **Tools** → **Deployments** →
**Plans**. Leave **Also export the records the accounts hold** ticked to bring their contacts and
opportunities too. Every account comes with its members, locations and business buying settings. Import the file on the
other site as you would any deployment package. Importing the same file again updates the accounts instead of copying
them.

## Deleting an account

Use **Actions** → **Delete** on the account's row and confirm. The contacts and other records it held are kept, now
outside any account.

## Importing contacts into accounts

When you import contacts from a spreadsheet, an **Account** column puts each contact in the account with that name.
A name that matches no account, or matches more than one, leaves the contact outside any account. When you export,
the column shows each contact's account.
