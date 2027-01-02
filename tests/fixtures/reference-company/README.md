# The reference company

Harbor & Pine Supply is a made-up company in Austin, Texas that sells workshop and office supplies, and delivers, assembles and repairs them. Its clock stands at Monday 7 December 2026, 09:00 in `America/Chicago`.

`tests/CrestApps.OrchardCore.ReferenceCompany` writes these tables into a site. `tests/CrestApps.OrchardCore.ReferenceCompany.Answers` works out the answers from the same tables without using any module, so a wrong number in a module can't hide behind the same mistake in the answers.

## Where the values come from

- Everything is invented for this repository. No name, address, price or record comes from a real person, company or data set.
- Names were put together from lists of common first and last names, and each was checked only against the others in the tables.
- Every email address ends in `example.com`, and every phone number is in the range 555-0100 to 555-0199 of its area code, which is kept for fiction.
- Amounts are chosen, not computed by the product. Where an answer needs arithmetic, the calculator does it from the tables.

## Files

- Each folder is a pack; `default` is the public one. A pack kept elsewhere is opened by its full path.
- A `.csv` file is one kind of record. The first column, `key`, names a row, and other tables refer to it by that key. The id of a record in a site is worked out from its kind and key (`ReferenceId`), so it is the same in every set-up.
- Dates and times are local to the company.
- `payments.invoice` is the key of an invoice, or `plan@date` or `agreement@date` for one that a recurring plan or an agreement made.
- `money.json` has the company's rules for billing: from which total a second person approves an invoice, how many days late it must be before it is chased, and the last day recurring billing ran by itself. November was not billed.
- `people.json` has the company's rules for time and pay: the employer, the pay periods, the holidays, when a meal is taken off, and when time sheets are handed in, approved and locked. `work-schedules.csv` says who works when, and `time-changes.csv` every day that went differently. Nobody's hours are written down as a total: the calculator and the site both add them up.
- `pay.raise` is a day and the new rate, and `pay.bankAccountChange` a day and the new account number. Tax, bank and case numbers are invented, and belong to ranges that are never given out.
- `traps.csv` names the rows that are there to be stumbled over, so a task can say which trap it uses.
- `invoices.disputed` is for the answers; in a site the dispute is a ticket of the service layer. `contact-opt-outs.csv` is written by the crm layer.
- `accounts.industry` and `contacts.billing` are for the answers and for writing tasks; they are not written into a site. `accounts.phone` and `accounts.currency` are on the account's billing documents only, not on the account.
- `manifest.json` has the SHA-256 of every other file, with LF line endings. A test fails when a file changed and the manifest did not, and prints the new one. Saved results name the pack they were made with, so a changed table makes older results another measurement.

`state-hashes.json`, next to the packs, has the hash of the business state of a site per layer of the default pack. Every set-up on every machine gives the same hash. A site with more layers has more features on, whose modules give the roles more permissions, so the hash of a layer is for a site with that layer and the ones it needs. It changes when a table changes, when a layer reads more of a record, and when a module writes a record differently; the last is worth a look before the hash is updated.

## People to know about

- Northside Dental and Northside Dental Group are two accounts, and two contacts are called Dana Reed.
- Marcus Webb left on 27 November 2026. Priya Nair started on 30 November 2026 and has a pay profile that isn't finished. Someone with no pay profile at all would show up on no screen of a pay run.
- Helen Ortiz is on leave, without pay.

## What may be chased

An invoice is chased when it was issued, is seven or more days late and still owes something, unless the customer disputes it, reminders are paused for it or for the account, the billing contact asked not to be written to, an unused credit covers it, or a credit note for all of it waits to be issued. An invoice paid in parts is chased for its late parts only. `MoneyAnswers.Invoices` gives every reason that applies. The aging report and a statement put the whole balance of such an invoice under the day its last part is due, so they don't say what is late; `InvoiceAnswer.LateAmount` does.

## What has been paid

People are paid every two weeks, six days after the period ends. Six pay runs are finished, up to the period that ended on 21 November. The run for 22 November to 5 December, paid on 11 December, was not started. `PeopleAnswers.Current` gives what everyone earned in it, what of that can be paid now, and why the rest can't be: a time sheet that isn't locked is not paid, and the run stops at a pay profile that isn't finished and at a bank account whose new numbers nobody verified. `PeopleAnswers.UnpaidTimesheets` has the sheet that was late for its own run. Taxes are not in the answers.

## What the service desk owes

The desk works from 8:00 to 17:00 on weekdays and is closed on the company's holidays, and only that time counts toward a target. `service.json` has those hours, `service-targets.csv` the targets by priority, and `ticket-events.csv` what happened to each ticket, in order. The time a ticket waits for the customer doesn't count, the time it is on hold does, and a new priority measures the time already used against its own targets. `ServiceAnswers.MissedBefore` gives the targets a ticket is going to miss between now and a moment, if nobody does anything; a target that was missed before now is in `Missed` only.

A visit takes its type's time and the time after it, on a technician who does that type, and is booked a day ahead at the earliest. `ServiceAnswers.FreeSlots` gives every time that is still free. `tickets.link` is for the answers: the site only has what the customer wrote.

## Who may be contacted

A lead may be contacted while somebody still works on it, in the ways the person didn't refuse. `lead-opt-outs.csv` has what they refused on their record, `address-opt-outs.csv` what was refused by an address or a number before anybody knew whose it was, and `do-not-call-list.csv` the numbers the company doesn't call. People who share a number count as one person. `CrmAnswers.Leads` gives the ways that are left and why the others are not. `activities.outcome` is empty for what is planned and not done yet; `leads.owner` is a person with a login, since only they can own one.

## Who has to learn what

`learning-requirements.csv` says who has to take a course or hold a certificate by when, and `learning-progress.csv` how many lessons of a course somebody finished, or `all`. Something due today is in time until the end of the day. `LearningAnswers.Training` has everyone's standing, and `LearningAnswers.ExpiringWithin` the certificates that end soon and have no newer one. Only people with a login can be enrolled, so nobody in the warehouse or on the road has a course.
