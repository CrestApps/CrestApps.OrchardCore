# CrestApps LLC on its own platform: handover

Local file, not part of any PR. Everything it describes is on `main` as of 2026-12-22 (`cd4ac194bd`, PR #1679); build your site from that or later. The plan is in `crestapps-llc-dogfooding-plan.md`, the import recipe in `crestapps-one-time-import.recipe.json`.

## 1. Set up the sites

### In the Default tenant

1. **Tools > Features**: turn on **Tenant Hierarchy Platform**.
2. **Multi-Tenancy > Tenants**: add the operations tenant with the **Blank site** recipe and its host name. Set it up with the right time zone (Las Vegas: America/Los_Angeles). Agreements, invoices and days all follow it.
3. **Multi-Tenancy > Tenant Hierarchy > Make a parent tenant**: pick the operations tenant. Set the limit of client sites, the setup recipe for them, the database and the address pattern.

### In the operations tenant

1. **Tools > Features**: turn on **Deployment**.
2. **Tools > Deployments > JSON import**: import the one-time recipe. It turns on 47 features and adds the agreement types, desks, stages, settings, two reports and six workflows.
3. Set up an e-mail provider before you send anything.
4. Choose a site theme.
5. Go through the values in section 2.

The six workflows are on as soon as you import. Turn off any that you don't want yet.

## 2. Values in the recipe to check

| What | Value now |
| --- | --- |
| Monthly price of the plans | 495, 995, 1,995 |
| Hours included a month | 2, 5, 12 |
| Price of an hour past the plan | 225, 200, 175 |
| Term, and raise at renewal | 12 months, 3 % |
| Payment terms | Net 7 |
| Payment reminders | 3 days before, on the day, then 3, 7 and 14 days after, between 9:00 and 17:00 |
| Retries of a failed charge | after 1, 3 and 5 days |
| Follow-ups of an unsigned proposal | after 2, 5 and 10 days |
| Mornings of grace before an overdue client is suspended | 7 |
| Mornings to wait for a payment method | 3 |
| Estimate valid, share link valid | 30 days, 60 days |
| Notices go to the user | `admin` (in 6 steps) |

Also a placeholder: the four parts of the master agreement, every e-mail text, the portal text, and the names of the desks and stages. Unused days are credited when an agreement is suspended or ends. Renewal proposals are drafted for you and sent by hand.

## 3. What only you can do

### Before the first client

- [ ] **Attorney.** Master agreement, consent to sign electronically (ESIGN, UETA in Nevada), payment authorizations and how they are revoked, automatic renewal, late and returned-payment fees. Ask too whether a person who authorized a fixed amount must be told before a different amount is taken.
- [ ] **Bank.** Agreement to originate ACH debits and credits, your originator numbers, and a test file the bank accepts. It must accept CCD and PPD credits, and CCD and WEB debits. Confirm the cut-off times, clearing days, return limits and same-day rules.
- [ ] **Stripe.** Enter your keys. Card payments were not tested, because that needs test keys. See section 5.
- [ ] **People.** Don't give one person the permissions to ask for a debit, make its file and send it. Nothing in the software stops that.
- [ ] **Each client account.** Add a billing contact and an account owner.

### Day to day

- **Bank files** go out when someone sends them, unless you set up automatic sending. Send the bank a test file first.
- **A debit counts as paid after 5 banking days.** A person can still dispute one for about 60 days.
- **An invoice that was paid in full and taken back by the bank is never charged again by itself**, and neither is a revision of it. There is no button to charge the saved payment method again. Send the client the invoice or its share link, or record the payment.
- **Send such a revision yourself after you issue it.** The site doesn't always e-mail it.
- **To verify a client's bank account**, two small deposits go out in a bank file. Release and send that batch under **Disbursement batches**. A business account gets them in the business format (CCD), so your bank must accept CCD credits.
- **"Not taken"** on a payment: check the provider's dashboard first.
- **Two e-mails about one bank authorization are normal**: one holds the signed text, the other is the notification.
- **Before you switch a client to automatic payment**, look at what they still owe.
- **Before you update an existing SQLite site** whose automatic charges had stopped: record what you collected another way, and cancel what you no longer want. All overdue scheduled charges are made after the update, however old.

## 4. What was proven on the test site

The clock of the test site was moved from December to May.

| # | Step | Result |
| --- | --- | --- |
| 1 | Import the recipe on blank tenants | Passed |
| 2 | Lead to account, contact and opportunity | Passed |
| 3 | Paid audit | Passed with a check recorded by hand; **card not run** |
| 4 | Proposal sent, left unopened, followed up | Passed |
| 5 | Signed on a phone: agreement, first invoice, client site | Passed |
| 6 | Bank account, small deposits, authorization | Passed |
| 7 | Bank file, clearing, automatic charge | Passed, one debit per invoice |
| 8 | Hours at 80 % and 100 %, overage billed | Passed |
| 9 | Debit refused for insufficient funds, three times | Passed |
| 10 | Debit disputed as unauthorized, client suspended | Passed |
| 11 | Paid from another account, site open again | Passed |
| 12 | Bank corrects an account number | Passed |
| 13 | Automatic renewal, renewal by proposal, upgrade | Passed |
| 14 | Credit note refunded | Passed |
| 15 | Aging, hours, returns, payments and MRR reports | Passed |

Limits of that proof:

- No real bank took part. The bank's answers were files made for the test.
- The bank file, returns and corrections still need your bank's own test.
- The runs used SQLite. The workflows were not run on SQL Server or PostgreSQL.
- The last runs were on the version just before the final commit of the guides PR (#1675). That commit, the bank account checks (#1678) and the revised invoice rule (#1679) are covered by automated tests, not by another run of the whole flow.
- The recipe was imported several times. Its workflows were updated once after that; the shipped copy of them is imported by an automated test.

## 5. Card payments to test with Stripe test keys

- [ ] Add a card; one with 3-D Secure; go back without finishing; add a second one.
- [ ] An automatic charge that succeeds, one that is declined (tried again after 1, 3 and 5 days), and one that needs the client to confirm.
- [ ] Pay from an invoice link, then refund a part.
- [ ] Cut the connection during a charge: there is still only one payment.
- [ ] Revoke the key during a charge: it stays open, then completes once the key works.
- [ ] Switch from test to live keys: test cards are not charged.

## 6. Known limits

- A client isn't told when their bank refuses a debit, only that the invoice is due again. When a client is suspended, only your team is told.
- "Pay selected" and installment plans can't use a bank account.
- An agreement type's page has no **Coverage** card. Coverage rules go on each agreement, or in a recipe.
- Time logged straight into Time Tracker doesn't count against included hours. Time on tickets and work orders does.
- Hours past the allowance are billed only when the agreement has an overage rate.
- Changes to an agreement can't be dated in the future.
- Anyone who may download bank files can read the amounts of the small deposits.
- A signed PDF on a Linux server needs a font installed.
- Every client account counts as a business. The first small deposits to a household's account go out in the business format too, and its bank may refuse them.
- Rare: someone cancels an automatic charge, and a revision of that invoice is issued at the very moment the hourly billing run reads it. The revision might still be charged. This was suspected from the code, never seen.
- Rare: after a returned part payment, a revision may not be charged by itself. Collect it by hand.

## 7. Follow-up work that was left out

| Work | Why it matters |
| --- | --- |
| Personal data export and erasure for Banking | Banking has none yet |
| A ticket opened from a conversation should link back to it | It shows a raw ID now |
| Charge included hours for time logged in Time Tracker | Set aside in decision D-3 |
| Move the older reminder loops to Follow-ups | Set aside in decision D-11 |
| Rebuild the rest of the PSA (#1558) in small PRs | Set aside in decision D-12 |
| 100 or more charges that always fail can hold up the others | Rare, was there before |
| Merge the two helpers that tell the site's day | Duplicate code |
| Three rare cases of revised invoices (#1679), and two of bank account corrections (#1673) | Low; each has a known fix |
| Tell the client when the bank refuses a debit | They only hear that the invoice is due again |
| A "charge the saved payment method now" button | There is none for an invoice whose payment was taken back |
