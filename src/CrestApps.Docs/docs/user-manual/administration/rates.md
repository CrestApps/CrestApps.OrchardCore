---
sidebar_label: Rates
title: Work roles and rate cards
description: "Set what an hour of work is billed: work roles, rate cards for everyone or for one account, after-hours multipliers, and a preview of the rate of any piece of work."
technical_manual:
  - modules/rates
---

Rates decide what an hour of work is billed. Time Tracker, tickets and invoices all ask the same rates, so you set them in one place.

| You need | |
| --- | --- |
| **Feature** | Rates |
| **Permission** | **Manage work roles and rate cards** to add and change them; **View bill rates** to see them; **View cost rates** to see what a person's hour costs |
| **Menu** | **Content** → **Rates** |

<AskYourAdmin />

## Add work roles

1. Go to **Content** → **Rates** → **Work roles** and select **Add work role**.
2. Enter a short **Code**, such as `TECH`, and a **Name**, such as **Technician**.
3. Select **Save**.

To give a person a default role, open them under **Staff**, and choose it on the **Rates** card. Their time is billed at that role's rate when the work names no other role.

## Add a rate card

1. Go to **Content** → **Rates** → **Rate cards** and select **Add rate card**.
2. On the **Rate card** card, enter a **Name**, and in **Applies to** choose **Everyone (the default card)** or the account, agreement or project the card is for. Choose the **Currency**, the **First day** and, if the card ends, the **Last day**. A **Default rate** prices work that no rate below prices.
3. On the **Rates** card, each row is a work role and each column a Time Tracker stage. Enter an hourly rate in a cell, or choose **×** and enter a multiplier of the role's rate, such as 1.5 for after-hours work. Leave a cell empty when the card has no rate for it.
4. Select **Save**. The card is a draft until you choose **Activate** in its menu on the **Rate cards** list. **Retire** stops a card pricing work, and **Copy as draft** starts a new card from its rates.

An account's own cards are on the **Service** tab of its page, where **Add rate card** starts a card for that account. An account's card wins over the default card.

## Check a rate

**Content** → **Rates** → **Rate preview** shows what an hour of work is billed on a day, for a role, a stage and an account, and which card decided it. With **View cost rates** it also shows what the person's hour costs.

## Import rate cards

To load many cards at once, import a CSV or Excel file under **Content** → **Import**, choosing **Rate cards**. Each row is one line of a card. Only draft cards are created or changed, and a row that can't be used is listed with its reason.
