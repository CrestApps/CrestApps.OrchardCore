---
sidebar_label: Set Up a PSA Site
title: Set up a site for a managed service provider
description: "Start a site with the PSA recipe, then follow the Get Started checklist: company profile, e-mail, business hours, service levels, stages and rates, agreements, accounts and staff."
technical_manual:
  - modules/psa
---

The **PSA** setup recipe starts a site for a managed service provider with a service desk, service levels, business hours, Time Tracker stages, work roles, a rate card and ready-made roles.

| You need | |
| --- | --- |
| **Feature** | PSA (the recipe turns it on) |
| **Permission** | **Manage the PSA settings** for Settings > PSA and Get Started |
| **Menu** | **Settings** → **PSA** |

<AskYourAdmin />

## Start the site

Choose the **PSA** recipe when you set up the site. Sign in as the administrator. Because the recipe asks people who manage rates, costs and security to sign in with two factors, you are asked to set up an authenticator app first.

## Follow the checklist

Go to **Settings** → **PSA** and open **Get Started**. Each step opens the page that does it and shows a check mark once it is done:

1. **Company Profile**: your company's name and time zone.
2. **E-mail Addresses**: the e-mail provider the site sends from.
3. **Business Hours**: the hours your desk works. The recipe adds Monday to Friday, 8:00 to 18:00.
4. **SLA Policies**: how fast tickets are answered. The recipe adds Gold, Silver and Bronze.
5. **Stages and Rates**: the stages time is tracked in and an active rate card. The recipe adds both.
6. **Agreement Types**: the agreements your accounts are on, when Agreements is on.
7. **Import Accounts and Contacts**: the businesses you serve and their people.
8. **Invite Staff**: the people who work tickets and track time.

## PSA settings

On **Settings** → **PSA**, choose the stage time on each desk's tickets starts in (it decides the rate the time is billed at) and the period time is approved for.

## Roles

The recipe adds roles such as **Service Desk Agent**, **Service Manager**, **Dispatcher**, **Finance** and **Portal Administrator**. Give people these roles under **Access Control** → **Users**, and change what each role may do under **Access Control** → **Roles**.

## Sessions and two-factor sign-in

The recipe signs people out after 30 minutes without activity and after 12 hours in any case. Change this under **Settings** → **Security** → **Session Policy**. To ask the people of one account to sign in with two factors, open the account, go to the **Members** tab and check **Require two-factor sign-in for this account's portal users**.
