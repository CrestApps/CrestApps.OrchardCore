# Time Tracker Approvals

The **Time Approval** feature (`CrestApps.OrchardCore.TimeTracker.Approvals`) approves people's Time Tracker time per period before it is billed or paid, and posts approved billable time.

- A period is the person's pay period (Payroll pay schedule), else the default of Settings > Professional services, else Monday to Sunday in the person's time zone.
- People submit from **Time Tracker > My Week**; the request goes through Approvals (approval type `TimeApproval`, seeded policy: the person's manager, or people with `ApproveTime` for the people they manage).
- Submitted, approved and posted time is locked (`ITimeEntryLock`); approved time is corrected by a reversal on the Time Entries page.
- Approval posts the period: a rate snapshot (`RateSnapshot`) for each billable-stage entry and, with Invoicing Billing, a billable item for the minutes the entry's agreement doesn't cover or that go beyond its balance, keyed by the entry. Work order time is skipped, and so are entries under a minute, time an invoice billed by hand and time on a record that isn't billed (`ITimeEntryBillingRule`, such as a no-charge ticket). The agreement cover reads the agreement's kind: fixed price and per incident bill no time, with Agreement Billing on, the hours past an agreement are left to the agreement, which bills them when the period closes; a retainer covers what its balance buys and is drawn by the time posted under it (`TimeAgreementUsageProvider`), and project task time counts against an agreement's hours (`ProjectTimeAgreementUsageProvider`); project task time is priced with the project's rate cards (`ITimeEntryRateScope`).
- With the Workforce Time Clock, approving a timesheet approves the same period, unless some of that time was submitted and waits for its approval request: then the request's approvers decide it; with Payroll, approved time can be handed to payroll as pay inputs.
- Recipe step and deployment step `TimeApprovals`, workflow events and tasks, and the Time Approval report data source (time approval compliance and time entries).

See the Technical Manual page `src/CrestApps.Docs/docs/modules/time-approval.md` and the User Manual page `src/CrestApps.Docs/docs/user-manual/workforce/time-approval.md`.
