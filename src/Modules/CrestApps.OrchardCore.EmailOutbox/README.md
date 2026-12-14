# E-mail Outbox

The durable templated e-mail outbox: it stores the e-mails a person waits for (a confirmation link, a requester notice), tries each one at once, tries again after 5 minutes, 15 minutes, an hour, 4 hours and 12 hours the ones the e-mail service didn't take, and prunes sent and given-up e-mails. Tickets and Mailing Lists send through it.

## Features

| Feature | Id | Description |
| --- | --- | --- |
| E-mail Outbox | `CrestApps.OrchardCore.EmailOutbox` | The outbox's store, migration, retry task and retention. It is enabled by the features that send through it. |

## Dependencies

None.

## Using it

Depend on `TemplatedEmailOutboxConstants.Feature` in your feature's manifest, reference this project with `PrivateAssets="none"`, and send through `ITemplatedEmailOutbox`. Don't call `AddTemplatedEmailOutbox()` from your own startup: Orchard Core gives each type one feature in a map the whole host shares, and a data migration may belong to only one, so a second feature registering the outbox takes down the tenant that starts it after the first. Register an `ITemplatedEmailOutboxObserver` with `AddTemplatedEmailOutboxObserver<T>()` to follow your e-mails' attempts.

## Contracts

- `CrestApps.OrchardCore.Abstractions` (`CrestApps.OrchardCore.Emails`): `ITemplatedEmailOutbox`, `ITemplatedEmailOutboxStore`, `ITemplatedEmailOutboxObserver` and `TemplatedEmailOutboxConstants`.
- `CrestApps.OrchardCore.Core` (`CrestApps.OrchardCore.Core.Emails`): the outbox, its store, index, migration, retry task and retention, and `AddTemplatedEmailOutbox()`.

## Documentation

See [Templated e-mails](../../CrestApps.Docs/docs/modules/templated-emails.md) in the technical manual.
