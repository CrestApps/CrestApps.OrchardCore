using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Banking.BankDebits;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.BankDebits;
using CrestApps.OrchardCore.Transactions;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Checkout for Bank Debits",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = CheckoutBankDebitsConstants.Features.Area,
    Name = "Pay by Bank Account",
    Description = "Lets payers add and verify a bank account, authorize debits and pay invoices and other balances from it, now or automatically. Debits go to the business's bank in ACH files.",
    Category = "Commerce",
    Dependencies =
    [
        CheckoutConstants.Features.Area,
        BankDebitsConstants.Features.BankDebits,
        TransactionsConstants.Features.Area,
        OrchardCoreFeatureIds.Jobs,
    ]
)]
