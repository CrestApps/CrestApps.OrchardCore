# Checkout for Bank Debits

Lets a payer pay an invoice or another balance from a US bank account by ACH debit. It connects Checkout with the Bank Debits feature of Banking: neither knows the other.

## Features

| Feature | Feature ID | Purpose |
| --- | --- | --- |
| Pay by Bank Account | `CrestApps.OrchardCore.Checkout.BankDebits` | A **Bank account** payment method for balances, the pages where payers add, verify, authorize and remove bank accounts, and refunds sent back by ACH credit. |

## Dependencies

- Checkout (`CrestApps.OrchardCore.Checkout`).
- Bank Debits (`CrestApps.OrchardCore.Banking.BankDebits`), which brings Direct Deposit and Payment Authorizations.

## Documentation

- [Bank Debits](https://orchardcore.crestapps.com/docs/modules/bank-debits)
- [Bank debits, for staff and payers](https://orchardcore.crestapps.com/docs/user-manual/finance/bank-debits)
