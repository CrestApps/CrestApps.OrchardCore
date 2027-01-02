---
sidebar_label: Professional Services Migration Toolkit
title: Professional services migration toolkit
description: The ContentTransfer import targets and CSV templates that bring accounts, contacts, assets, agreements, open tickets and rate cards over from another PSA system.
user_manual:
  - user-manual/service-desk/moving-from-another-psa
---

Moving a provider from another PSA system uses [Content Transfer](./content-transfer.md), the one import path of the solution. Each building block that owns a record registers its own import target; the [Professional Services](./professional-services.md) module only ships the sample files and lists them on **Settings > Professional services > Get started**.

| Record | Import target | Owner | Permission |
| --- | --- | --- | --- |
| Accounts | the `Account` content type | [Accounts](./accounts.md) | content import permissions |
| Contacts | the `Contact` content type (its `Account` column comes from `AccountContentImportHandler`) | Omnichannel CRM | content import permissions |
| Assets | `Assets.Asset` (`AssetsImportTarget`) | [Assets](./assets.md) | `ManageAssets` |
| Agreements and entitlements | `Agreements.Agreement` (`AgreementsImportTarget`) | [Agreements](./agreements.md) | `ManageAgreements` |
| Open tickets | `Tickets.Ticket` (`TicketsImportTarget`) | [Tickets](./tickets.md) | `ManageTicketSettings` |
| Rate cards | `Rates.RateCard` (`RateCardsImportTarget`) | [Rates](./rates.md) | `ManageRates` |

Each record target is an `IContentTransferRecordImporter` registered with `services.AddContentTransferImportTarget<T>()` in a startup that requires `CrestApps.OrchardCore.ContentTransfer`, so the import appears only when Content Transfer is on. The Professional Services recipe turns Content Transfer on.

## Templates

The templates live in the Professional Services module's `wwwroot/migration` folder and are served at `/CrestApps.OrchardCore.ProfessionalServices/migration/{file}`:

| File | Target |
| --- | --- |
| `accounts.csv` | `Account` |
| `contacts.csv` | `Contact` |
| `assets.csv` | `Assets.Asset` |
| `agreements.csv` | `Agreements.Agreement` |
| `open-tickets.csv` | `Tickets.Ticket` |
| `rate-cards.csv` | `Rates.RateCard` |

Every column of a template is a column its target reads, and each template imports on a fresh professional services tenant; an integration test guards both. Load them in the order of the table, since later files name the records of earlier ones.

## How the targets resolve references

- **Accounts** in every record file are found with `IPartyDirectory.FindOneAsync(PartyKinds.Account, text)` (in `CrestApps.OrchardCore.Parties.Abstractions`): an account id, or else exactly one account with that name, case ignored. No match or several matches fail the row.
- **Assets** are upserted by an `AssetExternalKey` with the source `Import`, so importing the file again updates them. The asset type is found by name; `AssetManager.ValidateAsync` checks the asset as the editor does.
- **Agreements** group their rows by agreement name and account: each row adds one entitlement (hours are stored as minutes). A new agreement starts from its agreement type when the `Type` column names one (`IAgreementTypeService.NewFromTypeAsync`), and an existing agreement with the same name and account (`AgreementStore.FindByAccountAndNameAsync`) is updated while it is a draft and refused otherwise. Unless a row says `Draft`, the agreement is activated through `IAgreementLifecycleService`, so activation runs its own checks. Consumption from the old system isn't carried over.
- **Tickets** are created through `ITicketService.CreateAsync` with `IsImport = true` and the channel `TicketsConstants.Channels.Import`: they get a number, desk routing and service-level targets, but no observer runs (no e-mail, workflow or webhook). The previous system's id is written at the start of the body and kept on the import entry (`Tickets.ImportedExternalIds` in the entry's properties), so an import that resumes skips them. Those ids are saved after each batch and each ticket at once, so the ticket's id is also made from the previous system's id and the subject: a row whose ticket exists is passed over, in a batch that stopped half-way and in a new upload of the same file alike. Tickets of two systems with the same number are told apart by their subject. A row without an id is created on every upload. There is no status column; imported tickets start in the type's first status.

## Moving more than these lists

Time entries, invoices and closed tickets are not part of the toolkit: keep them in the old system's archive, or load them with an Orchard Core data pipeline of your own. Contracts in progress start their entitlements full on the go-live date.
