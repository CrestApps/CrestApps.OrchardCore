# Time Tracker Approvals

The **Time Approval** feature (`CrestApps.OrchardCore.TimeTracker.Approvals`) approves people's Time Tracker time per period before it is billed or paid, and posts approved billable time.

- A period is the person's pay period (Payroll pay schedule), else the default of Settings > PSA, else Monday to Sunday in the person's time zone.
- People submit from **Time Tracker > My Week**; the request goes through Approvals (approval type `TimeApproval`, seeded policy: the person's manager, or people with `ApproveTime` for the people they manage).
- Submitted, approved and posted time is locked (`ITimeEntryLock`); approved time is corrected by a reversal on the Time Entries page.
- Approval posts the period: a rate snapshot (`RateSnapshot`) for each billable-stage entry and, with Invoicing Billing, a billable item for the minutes the entry's agreement doesn't cover or that go beyond its balance, keyed by the entry. Work order time is skipped.
- With the Workforce Time Clock, approving a timesheet approves the same period; with Payroll, approved time can be handed to payroll as pay inputs.
- Recipe step and deployment step `TimeApprovals`, workflow events and tasks, and the Time Approval report data source (time approval compliance and time entries).

See the Technical Manual page `src/CrestApps.Docs/docs/modules/time-approval.md` and the User Manual page `src/CrestApps.Docs/docs/user-manual/workforce/time-approval.md`.
