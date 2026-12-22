---
sidebar_label: Payment Authorizations
title: Payment Authorizations
description: "Ask a payer to sign what you may charge to their bank account or card, see what each authorization allows, and revoke it."
technical_manual:
  - modules/payment-authorizations
---

A payment authorization is a payer's signed permission to charge their saved bank account or card. It says what the payments are for, the most one payment may take, how often, and until when. Nothing is charged from this page: the parts of the site that take payments check here first.

| You need | |
| --- | --- |
| **Feature** | Payment Authorizations |
| **Permission** | **View payment authorizations and their evidence** to see them; **Manage payment authorizations** to request, revoke and change the settings; **Grant and revoke own payment authorizations** for payers |
| **Menu** | **Content** → **Payment authorizations**; **Settings** → **Payment authorizations** |

<AskYourAdmin />

## Before the first one

The built-in texts are drafts. Go to **Settings** → **Payment authorizations**, review each text with your attorney, and save your own.

- **Texts payers sign**: one text for each payment method. **Fields you can use** lists what is filled in for you, such as the payer's name and the largest amount. A changed text makes a new version, and authorizations already sent or signed keep theirs. The site adds what the authorization allows at the end of every text, so your own text doesn't have to repeat it.
- **Business name** and **How to revoke**: what the texts say about you.
- **Years to keep an authorization**: counted from the day it is revoked or ends. Ask your attorney how long you have to keep them.

## Request an authorization

1. Go to **Content** → **Payment authorizations** and select **Request authorization**.
2. Choose the **Payer** and the **Payment method**. Enter the **Name of the account or card**, its **Last four digits**, and the **Reference of the saved method** from your payment provider. Never enter a full account or card number.
3. Under **What it allows**, choose what is covered, and enter the **Most one payment may take**, **How often**, and the first and last day. **Description of the payments** is extra wording for the payer; it doesn't change what is allowed.
4. Under **Who signs**, enter the name and e-mail, or leave both empty to ask the payer's billing contact.
5. Select **Request signature**.

The person gets a link and signs on a phone or a computer. When you clear **E-mail the signing link**, the page shows the link once: copy it and send it only to that person. Whoever has the link can sign, so the authorization says who was shown it.

**Every two weeks** uses fixed two-week periods. The first one starts on the Monday of the week of the first day, and the text gives that date.

## Follow and revoke

The list shows each authorization with its payment method, what it allows and its status. Search, or filter by status and payment method.

| Status | Meaning |
| --- | --- |
| **Waiting to be signed** | Nothing can be charged with it yet |
| **Active** | Signed and in force |
| **Revoked** | Taken back by the payer or by you |
| **Expired** | Past its last day |
| **Not granted** | Declined, withdrawn or never signed |

Open one to see the exact text, who signed it and when, who was shown the signing link, the payments counted, and **Download signed copy**. When a name or the text can't be written as a PDF, there is no signed copy, and the page says why. The authorization is valid all the same.

- **Revoke** ends it at once. No new payment is allowed, and it can't be put back: request a new one instead. The person who signed is told.
- **Withdraw** closes a request nobody signed yet, and its link stops working. When the page says it could not be withdrawn, try again in a moment.
- **Send a new link** replaces a link that was lost or has expired.

## What the payer sees

A payer who has an account finds **Payment authorizations** in their user menu. They see their own and those of the accounts whose billing they manage.

- **Review and sign** opens an authorization that waits for them.
- **Revoke** ends one in force. They check **I want to revoke this authorization** first and may give a reason.
- **Download signed copy** gives the text with its certificate of signature.

They also get a copy when they sign and a confirmation when it is revoked, as a notification or by e-mail. When someone else signs for them, the payer's billing contact and the people who manage its billing get a copy too, with the name of who signed. Someone without an account gets no link: their copy says how to revoke.
