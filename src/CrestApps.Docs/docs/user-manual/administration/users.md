---
sidebar_label: Users
title: Users, Display Names and Avatars
description: Add people to the site, give them roles, and choose how their names and pictures appear on screen.
technical_manual:
  - modules/users
---

Everyone who signs in has a **user account**. Orchard Core gives you the user list, where you add people, reset passwords and give them roles. CrestApps adds a **display name**, so screens show *John Smith* instead of *jsmith*, and an **avatar**, a picture for each person. Use them when agents, supervisors and customers' records should show real names rather than sign-in names.

| | |
| --- | --- |
| **Menu** | **Access control** → **Users**; **Settings** → **User Display Name**; **Settings** → **User avatars** |
| **Permission** | Manage users (accounts); Manage the user display name settings; Manage the avatar settings |
| **Feature** | Users (Orchard Core); User Display Name; User Avatar |

<AskYourAdmin />

<YouTube video="users-roles" title="Video overview of users, roles, names and avatars" />

## Add a user and give them access

<YouTube video="users-roles" title="Video of reading the user list and adding a person" start={97} end={163} />


1. Open **Access control** → **Users** and click **Add User**.
2. Fill in the **User name** and **Email**. **Phone number** is optional and must start with the country code. For the **Password**, type one, or click **Generate password** and **Copy password** to pass it on. Tick the **roles** the person needs. The roles decide what the person can see and do. See [Roles and Permissions](roles.md).
3. If the display name boxes are shown, fill them in (see [Set a person's name](#set-a-persons-name)).
4. Save the user.

Each row of the user list shows the user name, the email address and a badge for each role. **Unconfirmed** means the person has not confirmed their email address yet. The **Search** box, and the **Role**, **Show** and **Sort** menus, narrow and order the list. The **Actions** menu on a row offers **Change password**, **Disable**, **Confirm email** and **Delete**.

Creating accounts, passwords, sign-in and registration are standard Orchard Core screens. See the [Orchard Core Users documentation](https://docs.orchardcore.net/en/latest/reference/modules/Users/) for those.

:::tip
To change what someone can do later, edit their user and change their roles. You rarely need to change a role itself.
:::

## Choose how names are shown

<YouTube video="users-roles" title="Video of choosing how names appear" start={225} end={268} />


Open **Settings** → **User display name**. It decides how a person's name is built everywhere the site shows a user.

| Field | What it does |
| --- | --- |
| **Display name format** | How the name is built. **Username** (the default) shows the sign-in name. **Display name** shows a free-text name each person has. **First middle last name** shows *John A Smith*. **Last, first middle name** shows *Smith, John A*. **Custom format** uses a pattern you type in **Liquid format**. |
| **Liquid format** | Only for **Custom format**. A pattern such as `{{ FirstName }} {{ LastName }}`. Ask a developer if you need something more advanced. |
| **Display name** | Whether the user editor has a **Display name** box: **Don't use**, **Optional** or **Required**. |
| **First name**, **Middle name**, **Last name** | The same three choices for each name box. A middle name is only part of the name when **Middle name** is not set to **Don't use**. |

Click **Save**. When a person has no name filled in, the site shows their user name instead.

Use this when you want full names everywhere: pick **First middle last name** and set **First name** and **Last name** to **Required**, so every account you add or edit must carry a full name.

### Where the name appears

- The user menu at the top of the admin screens.
- Author and owner badges in content lists.
- User pickers, such as the **Owner name** box on content items and user fields on content types.
- Searching **Access control** → **Users**: typing a name finds people by user name, display name, first, middle or last name.

## Set a person's name

1. Open **Access control** → **Users** and edit the user.
2. Fill in the **Display name**, **First name**, **Middle name** and **Last name** boxes. Only the boxes that are not set to **Don't use** are shown, and boxes set to **Required** must be filled in before you can save.
3. Save the user.

Only people who can edit user accounts see and change these boxes. Someone who edits only their own profile cannot change their name; ask your administrator to update it.

## Pick a content item's owner by name

When a content type shows the owner box, the **Owner name** box becomes a searchable list of users that shows their display names. Click **Browse users**, type part of a name, and pick the person.

In the content type's Common part settings you can also choose the **Permission defined editor**. It shows the owner box only to people who are allowed to publish the item.

## Avatars

<YouTube video="users-roles" title="Video of the avatar settings and the Avatar box on a user" start={268} end={295} />


Open **Settings** → **User avatars** to set how avatars work, then click **Save**.

| Field | What it does |
| --- | --- |
| **Require avatar** | Every user must have a picture before their account can be saved. |
| **Use default CSS styles** | Uses the built-in look for avatars. Leave it ticked unless a developer has styled avatars for your site. |

To give someone a picture, edit the user and use the **Avatar** box to pick or upload an image from the media library. Only image files are accepted. The box is shown only to people who have the **Manage Media** permission. The avatar appears next to the person's name in places that show who a user is.

## Audiences

<YouTube video="staff-user-audiences" title="Video of user audiences: adding an audience with rules from teams, skills and staff records" />

An audience is a group of people chosen by rules, such as "everyone in the Field team hired more than 30 days ago". Other features target an audience, so the people in it change as your teams, staff records and roles change. Turn on the **User Audiences** feature, then open **Content** → **User Audiences**.

The list shows the audiences you define and the ones features define (marked **Defined by a feature**, which you can't edit). Click **People** on any of them to see who is in it today.

To add one, click **Add audience** and fill in:

| Field | What it does |
| --- | --- |
| **Name** | The name people see. |
| **Technical name** | The name other features keep to find the audience. It can't change after you save. |
| **Description** | What the audience is for. |
| **Who is in it** | **People who match every rule**, or **People who match any rule**. |
| **Rules** | Pick a rule, then the values it matches; within one rule a person matches any value chosen. Click **Add rule** for another, or the bin to remove one. |

The rules you can pick depend on the features that are on: **In a role**, **Member of a team or its sub-teams**, **Hired at least some days ago**, **Employment type**, **Holds a skill**, **Holds a valid certification**, **Enrolled in a course** and **Cohort member**. Rules about staff look at active staff members who have a user account: a staff member without an account is never in an audience until one is linked. Click **Save**, then **People** to check the audience holds who you expect. **Actions** has **Delete**, which warns that features targeting the audience stop finding anyone in it.

## Cohorts

A cohort is a named group of people you keep by hand, such as "2026 new hires" or "Warehouse supervisors". Where an audience follows rules, a cohort holds exactly the people you add, so use it for a group no rule describes. Turn on the **Cohorts** feature, then open **Content** → **Cohorts**.

1. Click **Add cohort**, give it a **Name** (each cohort has its own) and, if you like, a **Description**, and click **Save**.
2. On the cohort's people page, add people:
    - **People**: search by name, user name or e-mail and choose one or more.
    - **Many at once**: paste user names or e-mail addresses, one per line or separated by commas.

    Click **Add to cohort**. People already in it are skipped, and the page tells you about any name that matches no user.
3. To take someone out, click **Remove** on their row.

The list shows how many people each cohort holds. **Edit** renames a cohort; **Delete**, in the row's menu, deletes it with its list of people. A cohort a course or learning path is linked to can't be deleted until you unlink it. Someone whose account is deleted leaves every cohort.

To target a cohort from a feature that uses audiences, such as required learning, add an audience with the **Cohort member** rule and pick the cohorts. Courses and learning paths can enroll a cohort's people directly: see [Enroll a cohort](../learning/enrollments.md#enroll-a-cohort).

## Sign in with an email code

<YouTube video="users-roles" title="Video of the sign-in page that offers an emailed code" start={295} end={320} />


With the **Sign in with an email code** feature on, the login page offers **Email me a sign-in code instead**. The user clicks **Email me a code** after entering their email, and gets an eight-digit code, which they type on the next page to sign in, without a password.

- A code works once, for ten minutes and five tries. A new code replaces the last one.
- A few codes can be sent to an email, and from one visitor, every fifteen minutes.
- The page answers the same way whether or not the email has an account, so it never tells anyone who is registered.
- Users who are disabled, locked out or use two-factor authentication sign in with their password as before.

Your site's email must be set up in Orchard Core's email settings for the codes to be sent.

### Let a person's sign-ins work again

After someone signs in with an emailed code, the account's password, external logins and passkeys are paused until that person confirms which are theirs. Someone who tries them on the login page is told so, and sent to sign in with an emailed code. When a code can't sign in to the account, for example because it uses two-factor authentication or can open the admin panel, the message links to the page behind **Forgot your password?** instead. No email is sent until they ask for one there. Setting a new password from that email resumes the password and removes the external logins and passkeys nobody has proved are the owner's; other two-factor methods stay. An account whose only two-factor method is a passkey keeps it: setting a new password resumes and removes nothing there, and the message says to contact an administrator. To help that person, choose **Disable two-factor authentication** in the menu of their row on the **Users** page. They can then set a new password as above, and turn on two-factor authentication again. Turning on two-factor authentication alone doesn't resume anything.

Someone who logs in with another service that isn't linked to the account yet is asked for the account's password first, and sees the message after it.

When your site doesn't let users reset their password, doesn't let them sign in with one, or sends them from the login page straight to its only external provider, the message only says to contact an administrator. You can also help someone who no longer reaches the mailbox. Their page under **Access Control** → **Users** shows **Sign-ins paused**.

1. Make sure the password, external logins and passkeys all belong to the account's owner. Whoever set or added them can sign in once you resume them, and setting a new password removes only the old password. If you aren't sure, leave them paused.
2. Select **Resume sign-ins**, then **Resume**.

A new password that the person sets from the email removes the external logins and passkeys the account had, because they may not have been theirs. The page after the reset says which ones were removed. The person can link their own external login again when they next log in with it, or later from their account, and add a passkey from their security settings.

You need permission to edit the user, and you can't do this for your own account.
