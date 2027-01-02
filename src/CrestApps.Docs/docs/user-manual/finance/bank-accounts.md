---
sidebar_label: Bank accounts
title: Bank accounts
description: "Keep business and payee bank accounts in one place, with numbers hidden, checked before payments and shown only to permitted people."
technical_manual:
  - modules/banking
  - modules/plaid
---

Bank accounts hold the accounts money is sent from and sent to: the business's own accounts, such as the one payroll is paid from, and the accounts of the people and organizations it pays, such as an employee's pay account. Checks, payments and payroll use these accounts instead of keeping account numbers of their own.

| | |
| --- | --- |
| **Menu** | **Banking** → **Bank Accounts**, and **Banking** → **My Bank Accounts for your own** |
| **Permission** | Manage bank accounts; Manage one's own bank accounts for your own; Reveal bank account numbers to see a full number |
| **Feature** | Bank Accounts (Banking module) |

<AskYourAdmin />

<YouTube video="banking-bank-accounts" title="Video overview of bank accounts: adding the business own account and a payee account, verifying, seeing a full number, removing and My Bank Accounts" />

## Add a bank account

<YouTube video="banking-bank-accounts" title="Video of adding a bank account" start={86} end={144} />

1. Open **Banking** → **Bank accounts** and choose **Add bank account**.
2. Fill in the account and its bank, and choose **Save**.

| Field | What it does |
| --- | --- |
| **Name** | The name the account is listed by, such as Payroll funding. |
| **Owner** | Who the account belongs to: a staff member, a user, a customer account or another kind of owner. Leave it empty for one of the business's own accounts. |
| **Account holder** | The name on the account, as the bank knows it. |
| **Account type** | Checking, Savings, Credit card, Line of credit, Cash or Other. Only checking and savings accounts send or receive bank files (ACH or EFT), and checks are drawn only on them. |
| **Bank name**, **Country**, **Currency** | The bank, its two-letter country code (such as US) and the account's currency (such as USD). |
| **Routing number** | The bank's number. A United States routing number has nine digits, and a number with a wrong digit is refused. In Canada, type the transit and institution numbers with a dash between them, such as 12345-001. |
| **Account number** | Stored protected. After you save, only its last digits show, such as ••••6789. To change it, type the new number; leave it empty to keep it. |
| **Last four digits** | Shown while no account number is stored. When you don't have the full number, such as for an account brought over from another system, enter its last digits so people can tell which account it is. Nothing is paid or printed from them, and entering the full number replaces them. |

A payee's account (one with an **Owner**) needs both numbers. One of the business's own accounts can be saved without them, such as a credit card or petty cash, or a bank account whose numbers you don't have yet. You can still write checks on it. You must enter the numbers before you print the check line on blank checks, send a bank file from it, or send money from or to it.

A new account is **Unverified**: no payment goes to it until it is checked.

### Checks card

<YouTube video="banking-check-layouts" title="Video of the default check layout of an account" start={320} end={345} />

One of the business's own accounts has a **Checks** card when the Checks feature is on. **Default check layout** is the layout the account's checks print with when you don't choose one, such as the layout of the pre-printed checks you load for it. See [Checks](./checks.md).

## Check an account

<YouTube video="banking-bank-accounts" title="Video of checking an account and setting its status" start={195} end={231} />

Open the account and set **Status** under **Verification**:

| Status | Means |
| --- | --- |
| **Unverified** | Entered, or its number changed, and not checked yet. |
| **Verification sent** | A check was started and no answer has come back yet. |
| **Verified** | Checked: payments can go to it. |
| **Failed** | The check failed, the bank sent a payment back, or the number no longer works. |
| **Closed** | No longer used. A closed account never opens again; add a new one instead. |

Write in **Reason** how you checked it, such as "Called the bank". When a feature that checks accounts for you is on, the page offers a **Check With** button for it.

Changing the routing number or the account number always takes the account back to **Unverified**. Save the new number first, then check the account and set it to **Verified**.

If the status changed while you had the account open, for example because a payment came back, saving the page leaves the new status alone. If you chose a status yourself, the page tells you what the status is now and saves nothing. Check whether your choice is still right, and save again.

The same happens when the numbers changed meanwhile, for example because the bank corrected them, and you chose **Verified**: check the account with the numbers it has now, then choose **Verified** again. A new account number you typed is not shown again after such a message, so type it again.

When you typed only one of the two numbers and they changed meanwhile, nothing is saved either: check that the other number on the page belongs to yours, and enter the account number again.

### Check a corrected account

A **Verified** account can also show **Check before paying**. Its number was corrected by a bank file that someone imported by hand. Debits go on, but no refund or deposit goes to the account.

1. Ask the account holder for the new number, by a phone number you already have, and compare the last digits.
2. Open the account, set it to **Unverified** and save.
3. [Verify it](#check-an-account) again.

### Check an account again

You can check any account again: set it to **Unverified**, save, and [verify it](#check-an-account). As long as the numbers stay the same, a customer who pays from the account doesn't have to allow the payments again. Until it is verified, nothing new is taken from it: debits that were asked for wait, and so do invoices that are charged to it automatically. What was already sent to your bank goes on.

If you enter another number, the customer has to allow the payments again.

## Link the bank instead

<YouTube video="banking-plaid" title="Video of where linking appears and what it does" start={189} end={243} />

When **Plaid Bank Account Linking** is set up, the account holder can link their bank instead of anyone typing the numbers: they sign in to their bank in a Plaid window and choose the account. The bank's own routing and account numbers are saved and the account is **Verified** at once, with **Plaid** as how it was checked. Their bank password goes to the bank, never to this site.

- On **Banking** → **My bank accounts**, choose **Add bank account**, then **Link your bank**. Enter the name of the account holder, choose **Link your bank** and follow the Plaid window. The account is named after the bank and its last digits unless you give it a name.
- To replace the numbers of an account you already have, open it and choose **Link your Bank instead**.
- An administrator can open any account and choose **Link with Plaid** from the action bar's menu, for example while sitting with the account holder, who signs in to their own bank.

If the bank can't give the numbers at once, nothing is saved and you can enter the numbers yourself. Some banks (such as Chase, PNC and US Bank) give an account number made for Plaid: if the account holder later removes Plaid's access at their bank, that number stops working, so the account becomes **Failed** with the reason. No payment goes to it, and payments from it end, until it is linked again or other numbers are entered and checked.

### Set up Plaid

<YouTube video="banking-plaid" title="Video of setting up Plaid" start={83} end={189} />

| | |
| --- | --- |
| **Menu** | **Settings** → **Plaid** |
| **Permission** | Manage Plaid settings |
| **Feature** | Plaid Bank Account Linking |

<AskYourAdmin />

1. In your Plaid dashboard, copy the client id and the secret of the environment you want: **Sandbox** links Plaid's test banks only, **Production** links real banks.
2. Under **Tools** → **Security** → **Secrets**, add a text secret holding the Plaid secret, such as one named Plaid.Secret. The Plaid settings never keep the secret itself.
3. Under **Settings** → **Plaid**, choose the environment, enter the client id, choose the secret and save. Choose **Test the connection** to check that Plaid accepts them.

The **Link your bank** buttons show once the Plaid feature is on and its settings work. Plaid bills each linked account. To turn Plaid off, empty the client id.

If your provider supplies the Plaid keys for you, the page says so and has nothing to fill in; **Test the connection** checks their keys.

## See a full account number

<YouTube video="banking-bank-accounts" title="Video of seeing a full account number" start={231} end={253} />

People with **Reveal bank account numbers** see **Show the full number** at the bottom of the account page. The number opens on a page of its own, and every time someone opens it, it is recorded in the Audit Trail with who and when. Ask your administrator to keep the Audit Trail on: the site also writes each opening to its log, but the Audit Trail is where you can look it up.

## Remove an account

<YouTube video="banking-bank-accounts" title="Video of removing or closing an account" start={253} end={285} />

**Delete** in an account's menu removes an account nothing uses. An account that checks or payments were made from or to can't be deleted, since they still name it: the page says why. Close it instead: set **Status** to **Closed**.

## Your own bank accounts

<YouTube video="banking-bank-accounts" title="Video of My Bank Accounts" start={320} end={386} />

**Banking** → **My bank accounts** lists the accounts you are paid into. Choose **Add bank account** to add one, or open one to change it. A changed account goes back to unverified until someone checks it. Choose **Close** in an account's menu when you no longer use it. You never see the full number of an account after you save it, and you never see anyone else's accounts.

## Move accounts to another site

<YouTube video="banking-automation-and-deployment" title="Video of moving bank accounts to another site with a deployment plan" start={289} end={360} />

Accounts move between sites with a deployment plan under **Tools** → **Deployments** → **Plans**: people who manage bank accounts can add the **Bank accounts** step to it. The account numbers are left out unless you tick **Include the account numbers**, which only people allowed to see full numbers can do. Keep such a file safe and delete it after the import.
