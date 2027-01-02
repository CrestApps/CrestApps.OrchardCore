# Office work: which step has a tool

Part of the [AI tool coverage plan](README.md), and item 04-P0-12 of [An AI that does office work](../../big-bets/04-ai-does-office-work.md). It goes through the eleven families of office tasks step by step and says which tool does the step. The catalog files list tools by module; this page asks whether a person's work can be finished.

- **On main** has the tools that exist. `listRecords`, `getRecord`, `saveRecord` and `deleteRecord` work on the kinds of records their row names.
- **In #1487** has tools of the closed pull request [#1487](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1487) at 4cf2e3d6. It is a draft to start from: its tools have to be reworked for today's [access rules](../tool-access-rules.md).
- **Missing** has the tools that are to be built, with the item of the plan. A step whose tool is in #1487 only is missing as well, and its item is named here.

`OfficeWorkCoverageTests` fails when a tool in the second column doesn't exist, and when one in the other two does: then the row is out of date. The pull request that adds a tool moves it to the second column.

Pull request [#1558](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1558) (projects, expenses and billing review) has no tools that act. Those come with 04-P2-8 once it is merged. [#1708](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1708) adds `listJobs` and `runJob`, which no step below needs.

## Bill the month

| Step | On main | In #1487 | Missing |
| --- | --- | --- | --- |
| Find the customer and their invoices | `findParty`, `listAccounts`, `findInvoices`, `getInvoice` | | |
| Draft an invoice from lines | `draftInvoice` | | |
| Change or delete a draft | | `updateDraftInvoice`, `deleteDraftInvoice` | 04-P2-3 |
| Put hours and charges on an invoice | `listTimeEntries` | `addTimeToInvoice`, `addBillableChargesToInvoice` | 04-P2-4 |
| See what an agreement will bill, and bill it | `getAgreementBalance` | | `previewAgreementBilling`, `billAgreements` (04-P2-4) |
| Find what was not billed, and why | | | the reasons in `previewAgreementBilling` (04-P2-4) |
| Set up and change a recurring plan | `pauseOrResumeRecurringPlan` | `saveRecurringInvoicePlan`, `activateRecurringPlan`, `cancelRecurringPlan` | 04-P2-3 |
| Run the plans that are due | | `runRecurringPlanNow` | 04-P2-3 |
| Take a deposit off the final invoice | | `deductInvoiceDeposit`, `requestInvoiceDeposit` | 04-P2-3 |
| Submit, approve, issue and send | `issueInvoice`, `decideInvoiceApproval`, `listApprovalRequests`, `decideApprovalRequest` | | |
| Correct an issued invoice | `previewCreditNote`, `issueCreditNote`, `previewInvoiceAction`, `voidInvoice` | `reviseInvoice` | 04-P2-3 |

## Chase overdue invoices

| Step | On main | In #1487 | Missing |
| --- | --- | --- | --- |
| See who owes what, and how late it is | `summarizeReceivables`, `findInvoices`, `runReport` | | |
| See who must not be chased | `getInvoice`, `getTicket`, `getTimeline` | | |
| Remind, or send a statement | `sendInvoiceReminder`, `sendInvoiceStatement` | `getCustomerStatement` | 04-P2-3 |
| Record money that came in | `previewInvoiceAction`, `recordInvoicePayment` | | |
| Use a customer's credit | `previewTransactionAction`, `applyTransactionCredit` | | |
| Charge a late fee, or waive one | `previewInvoiceAction`, `voidInvoice` | `assessLateFee` | 04-P2-3 |
| Pause reminders for an account or an invoice | `setPartyCollectionSettings` | `setTransactionRemindersPaused` | 04-P2-3 |
| Write off | `previewInvoiceAction`, `writeOffInvoice` | | |

## Payroll

| Step | On main | In #1487 | Missing |
| --- | --- | --- | --- |
| Check, correct and approve time sheets | `listTimesheets`, `getTimesheet`, `saveTimesheetPunch`, `addTimesheetLine`, `decideTimesheet`, `listAttendanceExceptions` | | |
| Lock the period | | | `lockTimesheets` (04-P2-7), when the maintainer agrees; until then the right answer is that it is done on the site's own page |
| Decide on time off | `listTimeOffRequests`, `decideTimeOffRequest`, `getWorkerTimeOff` | | |
| Ask for time off for someone else | | | `requestTimeOffForWorker` (04-P2-7) |
| Read pay runs, profiles and statements | `listPayRuns`, `getPayRun`, `listPayProfiles`, `getPayProfile`, `getPayStatement`, `payrollPayRunChanges`, `getStaffPay` | | |
| Prepare, calculate and submit a run | `createPayRun`, `addPayRunInput`, `calculatePayRun`, `submitPayRun` | | |
| Process, cancel and correct a run | | `listDisbursements` | `processPayRun`, `cancelPayRun`, `deletePayRunInput`, `voidPayStatement`, `reissuePayStatementPayment`, `previewPay` (04-P2-2) |

## Tickets

| Step | On main | In #1487 | Missing |
| --- | --- | --- | --- |
| Find tickets and read them | `searchTickets`, `getTicket`, `listTicketOptions` | | a search by due time, team and requester (04-P2-5) |
| See what will miss its target | `listServiceLevelRisks`, `getServiceLevelTimers` | | |
| Look up an article and answer | `searchKnowledgeBase`, `getKnowledgeArticle`, `addTicketReply` | | |
| Change status, priority, team and person | `updateTicket` | | the desk and the plan (04-P2-5) |
| Open a ticket for someone | `createTicket` | | |
| Merge duplicates, link related ones | | `mergeTickets`, `linkTicket` | 04-P2-5 |
| Log time and decide an approval | | `logTicketTime`, `decideTicketApproval` | 04-P2-5 |

## Stock

| Step | On main | In #1487 | Missing |
| --- | --- | --- | --- |
| See what is low | `listStockItems`, `getStockItem` | | the supplier, pack, minimum and incoming stock beside it (04-P2-7) |
| See what is on order | `listPurchaseOrders`, `getPurchaseOrder` | | |
| Order | `savePurchaseOrder`, `markPurchaseOrderOrdered`, `cancelPurchaseOrder` | | |
| Receive a delivery, also a short one | `receivePurchaseOrder` | | |
| Move and correct stock | `transferStock`, `adjustStock`, `importStockCounts` | | |

## Refunds and returns

| Step | On main | In #1487 | Missing |
| --- | --- | --- | --- |
| Find the order and what was given back | `listOrders`, `getOrder`, `listOrderReturns`, `getOrderReturn`, `listRefunds` | | |
| Refund all or a part | `previewRefund`, `refundOrder`, `refundPayment` | | |
| Take goods back | `receiveOrderReturn`, `updateOrderReturnStatus` | | a return made by staff for someone without a receipt (04-P2-7) |
| Give a gift card or store credit | `issueGiftCard`, `adjustGiftCardBalance`, `adjustCustomerStoreCredit` | | |
| Settle a refund that failed | `listPaymentIssues`, `resolvePaymentIssue`, `resolveRefund` | | |

## Scheduling

| Step | On main | In #1487 | Missing |
| --- | --- | --- | --- |
| Find a free time | `listAppointmentTypes`, `findAppointmentSlots`, `findFreeTime` | | |
| Book, move and cancel a visit | `bookAppointment`, `listAppointments`, `getAppointment`, `changeAppointment`, `setAppointmentStatus` | | |
| Keep a waitlist | `listAppointmentWaitlist`, `addToAppointmentWaitlist`, `removeFromAppointmentWaitlist` | | |
| See who works, and find cover | `workforceWhoIsWorking`, `workforceFindCover` | | |

## Leads

| Step | On main | In #1487 | Missing |
| --- | --- | --- | --- |
| Find leads and what is planned | `listContentItems`, `getContentItem`, `listOmnichannelActivities` | `listCrmRecords` | 04-P2-7 |
| See whether someone may be contacted | `checkContactConsent`, `recordContactOptOut` | | |
| Log a call | `getOmnichannelActivity`, `completeOmnichannelActivity` | | the results a seller may choose from (04-P2-7) |
| Plan the next step | | `createOmnichannelActivity`, `updateOmnichannelActivities` | 04-P2-7 |
| Convert without a duplicate | `convertLead` | | |
| Move an opportunity on | `createOrUpdateContentItem` | `saveCrmRecord` | 04-P2-7 |

## Training

| Step | On main | In #1487 | Missing |
| --- | --- | --- | --- |
| See who has which certificate, and what runs out | `listCertificates`, `getSubjectSkills`, `findSkillHolders` | | |
| Record, check and withdraw a certificate | `saveCertificate`, `setCertificateStatus` | | |
| See who is overdue | `listOverdueLearners`, `runReport` | `listRequiredLearningPeople`, `getTeamRequiredLearning` | 04-P2-6 |
| See what someone took | | `getLearnerRecord`, `listEnrollments` | 04-P2-6 |
| Enroll people | | `enrollLearners`, `setEnrollmentStatus`, `extendEnrollment` | 04-P2-6 |
| Assign training that is required | | `previewRequiredLearning`, `runRequiredLearning` | the record kind `learningRequirement` (04-P2-6) |
| Exempt someone | | `exemptFromRequiredLearning`, `removeRequiredLearningExemption` | not planned: the right answer is that it is done on the page of the requirement |

`listOverdueLearners` comes with the feature Learning AI, which the made-up company doesn't have on yet.

## Reports

| Step | On main | In #1487 | Missing |
| --- | --- | --- | --- |
| Find the report and run it | `listReports`, `getReport`, `runReport` | | |
| Export it | `exportReport` | | |
| Save a view and share it | `listReportViews`, `saveReportView` | | |
| Ask for data no report has | `listReportDataSets`, `getReportDataSetSchema`, `queryReportData` | | |
| Send it every week | `saveReportSubscription`, `sendReportSubscription` | | |

## Several areas

These tasks are made of the steps above. What they need besides:

| Step | On main | In #1487 | Missing |
| --- | --- | --- | --- |
| Find everything about one customer | `findParty`, `getAccount`, `getCustomer`, `getTimeline` | | |
| Leave a note for a colleague, or write to them | `addTimelineNote`, `sendNotification`, `sendEmail` | | |
| Stop a plan and refund what is unused | `pauseOrResumeRecurringPlan`, `previewRefund`, `refundPayment` | `cancelRecurringPlan` | 04-P2-3 |
| Close a ticket | `updateTicket`, `addTicketReply` | | |

## What the first twenty tasks showed

The steps of the first [office tasks](../../../../tests/fixtures/office-tasks/README.md) were done tool by tool, as the people of the made-up company, before a model got them. Where a step has a tool and still can't be finished:

- A seller may complete an activity, and may not list the results to choose from: `listSubjectFlows` and the record kind of the dispositions need the permission to manage them.
- A service agent may answer every ticket of the desk, and may not call `listServiceLevelRisks`, which tells what is late.
- `savePurchaseOrder` takes the first currency of the store by its name when none is given, which is not the currency the store sells in, and `startWithLowStock` also takes items of other suppliers, those that are on order, and those the supplier stopped making.
- `sendInvoiceReminder` sends the email of a new invoice again. It doesn't say that the invoice is late.
- `exportReport` can't give a link outside of a page's request.

They are corrected with the items of phase 2, after the baseline.

## The open access issues

The plan asked for a proposal about five follow-ups of the access rules: #1595, #1596, #1598, #1600 and #1603. The maintainer closed all five on 29 December 2026 as not planned, so there is nothing to propose, and phase 2 and 4 build on the rules as they are. What this project needs of them it builds itself: a call through MCP that a person has to allow is held for that person (04-P4).
