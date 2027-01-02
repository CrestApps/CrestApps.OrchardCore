---
sidebar_label: Work Orders
title: Work Orders
description: "Work orders with types, checklists, service levels in business hours, parts from van stock, invoices, follow-ups and workflow events."
user_manual:
  - user-manual/field-service/work-orders
---

The **Work orders** module (`CrestApps.OrchardCore.WorkOrders`, with `WorkOrders.Abstractions` and `WorkOrders.Core`) keeps the jobs done for customers. A work order is made from a type, which gives it its duration, priority, checklists, lines, service level and billing; it then moves through its statuses until it is completed, invoiced and closed.

The admin screens are described in the User Manual: [Work Orders](../user-manual/field-service/work-orders.md).

<YouTube video="field-service-work-orders-setup" title="Narrated video of setting up a service level, a checklist, a work order type and a sub-status" />

With the **Orchard Core AI Agent** feature on, the **Field service setup agent** does that setup in a chat: it lists, saves and deletes work order types, checklists, service levels and sub-statuses, saves service agreements and makes their work orders, and works with service territories and assets. Its tools are listed under [Work order tools](../ai/tools.md#work-order-tools).

<YouTube video="field-service-ai-setup-agent" title="Video of setting up Work Orders by chat with the Field Service Setup Agent" />

## Features

| Feature | Id | Depends on |
| --- | --- | --- |
| Work Orders | `CrestApps.OrchardCore.WorkOrders` | — |
| Service Agreements | `CrestApps.OrchardCore.WorkOrders.Agreements` | Work Orders |

The module works with other features when they are on:

| Feature on | What it adds |
| --- | --- |
| Inventory | Lines can name a stock item; parts used come off a stock location, such as a van's, with `IInventoryService.ConsumeAsync` and the work order as the reference. Counted parts are used in whole units. |
| Invoicing | With Invoicing on, completing a billed work order makes an issued invoice instead (`InvoicingWorkOrderBilling`, priority 10): labor as service lines and parts as item lines, billed to the payer below, with the work order as its source and its number as the reference, once per work order. The work order keeps the invoice (`WorkOrder.InvoiceId`) and links to it. |
| Transactions | Without Invoicing, completing a billed work order makes an outstanding invoice (`ReferenceType` `WorkOrder`, source `WorkOrders`, due in 30 days) with an invoice number. Its payer is the work order's account (so the account's admins see and pay it), else its customer user, else its CRM contact, with the work order's contact as `PayerContact`. The customer user owns it; a work order with no user is owned as a guest (the work order id), reached at the contact's e-mail when the contact is who pays. When an account pays, the contact at the job isn't asked to pay and isn't told what the account pays with: reminders and receipts go to the account's billing contacts, and when it has none, a [payment issue](transactions.md#payments-and-refunds) tells staff. An Invoicing invoice still goes to the contact as its bill-to contact. |
| Geo | A new or changed service address gets the territory it is in, and is queued for geocoding (`WorkOrderServiceAddress`). |
| Assets | A work order can be for assets; the asset page links to the asset's work orders. |
| Workflows | The five work order events. |
| Skills | A type's required skills (with the lowest level) and certifications are edited on its page, for Dispatch. |
| Dispatch | Visits for each work order, shown in a panel on its page. |
| Tickets | A ticket becomes a work order from its page (`Source` `Ticket`, the ticket as `SourceId`), and the ticket hears when the work order is completed or canceled. See [Tickets](tickets/integrations.md#work-orders). |

## Records

All live in the `WorkOrders` YesSql collection.

- **`WorkOrderType`**: `Name`, `Color`, `DefaultDurationMinutes`, `RequiredSkills`, `RequiredCertificationIds`, `CrewSize`, `RequiredEquipmentTypeIds`, `ChecklistTemplateIds`, `DefaultLines`, `ServiceLevelPolicyId`, `BillingMode` (`NotBillable`, `FixedPrice`, `TimeAndMaterials`), `Currency`, `FixedPrice`, `DefaultPriority`, `RequiresSignature` and `RequiredPhotos`.
- **`WorkOrder`**: `Number` (`WO-000001` and on, from the `WorkOrders.WorkOrder` series of the shared locked `INumberSequence`, which a site with earlier work orders starts after its highest number), `TypeId`, `Priority` (`Low`, `Normal`, `High`, `Urgent`), `Status` (`New`, `Ready`, `Scheduled`, `InProgress`, `OnHold`, `Completed`, `Closed`, `Canceled`), `SubStatusId`, `Summary`, `Description`, the customer (`CustomerId`, `CompanyId`, `ContactId`) and `Contact` (name, phone, email), `ServiceAddress` (an `Address`), `AccessNotes`, `TerritoryId`, `AssetIds`, the window (`EarliestUtc`, `LatestUtc`), `Sla`, `RequiredSkills`, `EstimatedMinutes`, preferred and excluded workers, `Lines`, `Checklists` (each a copy of its template's questions with the answers), `Attachments`, `Signatures`, `Notes` (the history), `Source` with `SourceId`, `ParentWorkOrderId` (follow-ups), `InvoiceTransactionId` and when and by whom it was completed and closed.
- **`WorkOrderLine`**: `Kind` (`Product`, `Service`, `Labor`, `Expense`), `ProductId`, `StockItemId`, `Description`, `QuantityEstimated`, `QuantityUsed`, `UnitPrice`, `LocationId` (where the parts came from) and `Billable`.
- **`ChecklistTemplate`**: `Name` and `Questions`: `Section`, `Text`, `Kind` (`YesNo`, `PassFailNA`, `Text`, `Number`, `Choice`, `MultiChoice`, `Photo`, `Signature`, `MeterReading`, `Date`), `Required`, `Help`, `Min` and `Max`, `Unit`, `Choices`, `MinPhotos`, `Meter` and `Rule` (a shared `ConditionRule` from `CrestApps.OrchardCore.Conditions`: the question shows only when an earlier answer is a value; the editor's **Shown when** column picks an earlier saved question and the answer, and refuses one that depends on itself or a later question). A question under a hidden question is hidden too, and a required question that is hidden isn't asked for when the work order is completed. Checklists saved before 3.0 kept the condition as `ShowWhen` (`QuestionId`, `EqualsValue`): templates are converted by a migration, a work order's copy is read the same way, and the `WorkOrders` recipe step still accepts it.
- **Service level policies** are the shared ones of [Service Levels](service-levels.md), in the `WorkOrders` scope; a type names one in `ServiceLevelPolicyId`. Work Orders keeps the statuses that pause a policy's timers in its `WorkOrderServiceLevelSettings` (`PauseStatuses`), in the policy's `Properties`.
- **`WorkOrderSubStatus`**: `Name`, `ParentStatus`, `Color` and `PausesSla`.

Each settings record has its own index table (`WorkOrderTypeIndex`, `ChecklistTemplateIndex`, `WorkOrderSubStatusIndex`). `WorkOrderIndex` keeps the number, type, status, whether it is open, priority, summary, customer, territory, due times, creation time and source; `WorkOrderAssetIndex` has a row per asset.

## Behavior

`WorkOrderService` does everything to a work order, and the pages, API and tools go through it.

- **Places.** With Geo on, the editor places the job with a pin on the map; a pinned place is kept (`GeocodeSource` `Pin`) and gives the territory, and an address without one is geocoded in the background.
- **New work orders.** `NewAsync(typeId)` makes a work order with the type's defaults and copies of its checklists. `CreateAsync` gives it its number and due times, runs the `IWorkOrderHandler`s and starts the **Created** event. `UpdateAsync` runs them again, so a changed address is placed again.
- **Statuses.** `ChangeStatusAsync` allows only the usual moves (`WorkOrderStatusRules`): a closed or canceled work order doesn't move, a completed one can be closed or reopened, and canceling needs a reason. A sub-status must belong to the status.
- **Service levels.** A new work order starts a **Response** (`FirstResponse`) and a **Resolution** timer on the shared [Service Levels](service-levels.md) block, from its type's policy at its priority, counted in the policy's business hours schedule or around the clock. Moving it to Ready, Scheduled or In progress is the first response. Its timers stop in a pause status of the policy or a sub-status that pauses them, and start again, in business time, when it leaves. Completing or closing it resolves it; canceling it cancels its timers; a new priority retargets them, keeping the time used. `WorkOrderService` does this through `WorkOrderServiceLevels` and copies the due times and flags to `WorkOrder.Sla`, which the list, the index and the reports read. The shared monitor raises warnings and breaches, and `WorkOrderServiceLevelObserver` turns them into the **Work Order Service Level Warning** and **Work Order Service Level Breached** events, once each. Policies Work Orders kept before are copied to shared policies by the version 3 data migration; see [Service Levels](service-levels.md#work-orders).
- **Parts.** `UsePartAsync` records what was used on a line; for a counted part it takes the units off the chosen location through every `IWorkOrderPartsService`, refusing more than the location has.
- **Checklists.** `AnswerAsync` checks an answer fits its question: yes or no, pass, fail or N/A, a number in range, one of the choices, or a date.
- **Finished work orders.** A completed, closed or canceled work order takes no more answers, signatures, files or parts, so what was signed for stays as it was; notes can still be added. Reopen a completed one (move it to In progress) to correct it. A file or signature image given by path must be in the media library, when Media is on; the technician app's own are kept wherever its `IFieldFileStore` puts them (`SignStoredFileAsync`, `AttachStoredFileAsync`).
- **Values.** A visit date outside 1900 to 2999, a priority that isn't in the list, and a used quantity over 1,000,000 are refused.
- **Completing.** `CompleteAsync` refuses a work order with a required question unanswered (one shown by its condition), without a signature its type requires, or with fewer photos than it needs. It then bills it through the `IWorkOrderBilling` with the highest `Priority`, with a `WorkOrderBillingRequest` (`WorkOrderBillingRules.CreateBillingRequest`): the amount, the currency, the payer (the account, else the customer user, else the contact), and the lines, which are the billable lines at their used quantities (or planned ones for services not yet recorded), or one line at the agreed or fixed price. The completion is saved before it is billed, so a billing that fails leaves the work order completed, with a note that it couldn't be invoiced. It then stores the result's transaction and invoice, and starts the **Completed** event. A billing that only posts an amount implements the older `InvoiceAsync(workOrder, amount, currency)` and gets the request method from it.
- **Follow-ups.** `FollowUpAsync` makes a new work order of the same type for the same customer, contact, place and assets.

## Service agreements

The **Service Agreements** feature adds recurring visits, such as preventive maintenance, to the agreements of the [Agreements](./agreements.md) module. An agreement is the Agreements module's record (number, name, status, account, period, time zone, covered hours); Work Orders keeps its visits on it as **`WorkOrderAgreementTerms`** (in the agreement's properties): the customer (`CustomerId`, when the visits are for a person), `Contact`, `ServiceAddress`, `AccessNotes`, `AssetIds`, `Schedules`, and `Pricing` (`Included` or `PerVisit`) with `PricePerVisit`. The agreement editor gets a **Visits** panel for them (`WorkOrderAgreementTermsDisplayDriver`), and the agreement's own rules check them through `IAgreementTermsValidator`.

- **`AgreementSchedule`**: `Name`, `TypeId`, `Rule` (an RFC 5545 rule, expanded from the start date with the Calendars recurrence engine), `LeadDays` (14) and `AssetIds` (picked on the schedule's row; none means the agreement's assets).

`ServiceAgreementScheduler` runs every agreement in force each hour (and from the agreement's visits page, `Admin/work-orders/agreements/view/{id}`). For each schedule, it makes the work order of every visit day within the lead time that has none yet: the source is `Agreement` and the source id is the agreement, schedule and day, so each visit gets one work order however often it runs. The work order's window is the visit day in the agreement's time zone, across daylight saving changes; it copies the customer, place and assets, names the agreement (`AgreementId`), and its `AgreedPrice` (zero when included, the price per visit otherwise) replaces its type's billing, in the agreement's currency (`AgreedCurrency`), or the type's when the agreement has none. The Agreements module expires an agreement past its end and tells when one comes within its notice; for an agreement with visits that starts the **Service Agreement Expiring** event. The billable labor of a completed work order that names an agreement (its labor lines' used hours) counts against the agreement's covered hours (`IAgreementUsageProvider`), unless the work order was billed itself: for its time and materials, or at a price per visit. The agreement permissions (`ManageAgreements`, `ViewAgreements`) cover the pages; a site that had the old `ManageServiceAgreements` permission gives its roles `ManageAgreements` when it upgrades (below).

**Upgrading.** Work Orders used to keep its own `ServiceAgreement` records. On an older site the Service Agreements migration asks for the `WorkOrders.ServiceAgreements` resumable step, which moves each stored agreement to the Agreements module in the background, with the same id (so work orders keep pointing at it) and number, and its visits, place, contact, assets and pricing as its Work Orders terms (`ServiceAgreementUpgrade`). It copies them as they were stored, without checking them again, logs any that fail and runs again every minute until every one has moved; running it again moves nothing more. It then gives the roles that had `ManageServiceAgreements` the `ManageAgreements` permission (`RolePermissionMigrations`).

## Workflow events

<YouTube video="field-service-workflows-and-ai" title="Video of the work order events of a workflow" start={80} end={157} />

| Event | Starts when | Input |
| --- | --- | --- |
| Work Order Created | A work order is created. | |
| Work Order Status Changed | Its status or sub-status changes. | `PreviousStatus` |
| Work Order Service Level Warning | It is close to missing a target. | `Target` |
| Work Order Service Level Breached | It misses a target. | `Target` |
| Work Order Completed | It is completed. | |
| Service Agreement Expiring | An agreement comes within its notice of its end date. | `AgreementId`, `Number`, `Name`, `EndDate` |

The five work order events can each be limited to some work order types, on their **Settings** card in the workflow editor; **Service Agreement Expiring** has no settings. In the editor they are the cards of the **Work orders** group of the **Activities** list. Every event's input has `WorkOrderId`, `Number`, `TypeId`, `Status`, `Priority`, `Summary`, `CustomerId` and `TerritoryId`.

## Bookings, dispositions and contacts

Work Orders links up with three other features when they are on.

- **Scheduling** (`CrestApps.OrchardCore.Scheduling`). A work order type lists, under **Bookings**, the appointment types whose bookings make work orders of it (`WorkOrderType.AppointmentTypeIds`). An `IAppointmentObserver` (`AppointmentWorkOrderObserver`) acts on each confirmed booking of one of those types, after it is saved:
  - it makes a work order with the appointment type's name as its summary, the customer's name, phone and email as the contact, and the booking's notes as the description (source `Appointment`, the booking's id), once per booking. The booked time is when the technician arrives: the window starts at the booking's start and ends at its end plus the job's length, so dispatch can fit the whole job;
  - rescheduling moves the work order's window the same way and adds a note;
  - canceling cancels the work order, with the booking's reason.

  The type editor lists the appointment types through `IWorkOrderLookup.AppointmentTypesAsync`. With Dispatch on, those appointment types offer only the times a technician can take the job (see [Dispatch](dispatch.md#booking-capacity)).
- **Omnichannel Management** (`CrestApps.OrchardCore.Omnichannel.Managements`). The **Create work order** subject action (`CreateWorkOrder`) makes a work order of the chosen type, and optionally priority, when its disposition is chosen. The work order has the activity's contact, the notes' first line as its summary, the whole notes as the description, and the number the activity reached as the contact phone. It is made once per activity (source `Activity`, the activity's id); Dispatch then gives it a visit.
- **Contacts.** A CRM contact's page (any content item with `OmnichannelContactPart`) shows a **Work orders** card with the contact's latest ten work orders and a **New work order** menu of types. A work order started there keeps the contact (`ContactId` and the contact's name).
- **Customers, accounts and contacts in the editor.** The company a work order or service agreement is for is an account of the [Accounts](./accounts.md) module (`AccountId`), the same record the CRM and Commerce B2B use, so everything kept on the account is there for field service too. With Assets on, the editors pick the customer (`CustomerId`, a user id: party kind `User`, not a Customers record id), the account and, for work orders, the CRM contact (`ContactId`) by name, through the same party sources as the asset owners (`IPartyDirectory`, in `WorkOrderCustomers`); only the kinds with a source show. A work order with no account chosen takes the account of its contact (the account's list the contact is in) or, with **Account members** on, the account its customer is a member of (`IAccountMemberService`): from the editor, the contact's **New work order**, or the **Create work order** subject action. With no service address typed, a work order or agreement takes the address of the account's first location (**Account Locations**, `AccountLocationsPart`).
- **Accounts.** With the Accounts feature on, an account's page (`DetailAdmin`) shows **Work orders** (with **New work order**), **Assets** and, with Agreements on, **Agreements** (with **New agreement**, from the Agreements module) in its **Service** tab (`AccountPageTabs.Location(AccountPageTabs.Service, ...)`), each started with the account chosen. Other agreements, such as billing, can be added the same way: a record with an `AccountId` and a display driver for `AccountPart`. The account picker searches through the Accounts module (`AccountsConstants.RouteNames.Search`), which lists only the accounts the user may view; the customer and contact pickers search `Admin/api/crestapps/work-orders/customers/search?kind=&query=` (Manage work orders). A contact picked with no contact name typed gives the work order its name, and the work order's page shows the names, with a link to the contact.

## Extending

- `IWorkOrderHandler`: change a work order before it is created or saved.
- `IWorkOrderObserver`: hear about the events after they happen.
- `IWorkOrderPartsService` and `IWorkOrderBilling`: take parts off stock and invoice, in place of Inventory and Transactions.
- `WorkOrderPanels`: a display driver for it adds a panel, placed in the Content zone, to the work order's page.
- `DisplayDriver<WorkOrder>`: adds a section to the work order editor (**New work order** and **Edit**), which is built with `IDisplayManager<WorkOrder>`. The built-in fields are one driver, `WorkOrderFields_Edit` at `Content:1`. Register yours with `services.AddDisplayDriver<WorkOrder, TDriver>()`, place it after (`Content:5`), bind your own view model with the driver's `Prefix`, and report errors under it (`$"{Prefix}.Field"`): any error keeps the work order from being saved, and the editor cancels the session, so records your driver wrote while the editor was updated are not kept either.

## Recipes and deployment

<YouTube video="field-service-administration" title="Video of copying the work order setup with a deployment plan" start={298} end={359} />

The `WorkOrders` recipe step creates or updates, by `ItemId`, checklists (`Checklists`), sub-statuses (`SubStatuses`), types (`Types`, which name their checklists and service level policy by id) and, with Service Agreements on, agreements with visits (`Agreements`, in the form Work Orders kept them, made as agreements of the Agreements module with their visits as terms). The **Work order settings** deployment step exports them, the agreements with visits only when asked, since their customers, places and assets must be on the other site too; the `Agreements` step of the Agreements module carries every agreement. Policies travel in the `ServiceLevelPolicies` step of [Service Levels](service-levels.md); put it before the `WorkOrders` step. A `ServiceLevels` section in an older `WorkOrders` step is still read and copied to shared policies. Work orders themselves aren't exported: they carry numbers and service level timers of the site they belong to.

## Permissions

<YouTube video="field-service-administration" title="Video of the field service permissions" start={197} end={256} />

| Permission | Allows |
| --- | --- |
| `ManageWorkOrderSettings` (the role editor shows it as "Manage work order types, checklists and service levels") | Types, checklists and sub-statuses. Service level policies need `ManageServiceLevelPolicies`. |
| `ManageWorkOrders` (Manage work orders) | Creating and working work orders. |
| `ViewWorkOrders` (View work orders) | The work order list and pages. Implied by Manage work orders. |
