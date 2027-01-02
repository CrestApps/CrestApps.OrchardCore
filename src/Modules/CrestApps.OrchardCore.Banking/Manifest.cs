using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Addresses;
using CrestApps.OrchardCore.Banking;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.BankDebits;
using CrestApps.OrchardCore.Banking.Checks;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.EftOrigination;
using CrestApps.OrchardCore.PaymentAuthorizations;
using CrestApps.OrchardCore.Resources;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Banking",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = BankingConstants.Features.Banking,
    Name = "Bank Accounts",
    Description = "Bank accounts for any module that sends money by bank: the business's own accounts and those of the people and organizations it pays. Account numbers are protected at rest and show only their last digits, routing numbers are checked, accounts are verified, and showing a full number needs its own permission and is written to the Audit Trail.",
    Category = "Finance",
    Dependencies =
    [
        ResourcesConstants.Feature.Area,
    ]
)]

[assembly: Feature(
    Id = ChecksConstants.Features.Checks,
    Name = "Checks",
    Description = "Check printing for any module that pays by check: layouts for blank or pre-printed stock with calibration, signatures and the check line (MICR), a check register numbered per bank account, printing to one PDF with vouchers, void, reissue, reprint, stop payment, stale and cleared checks, and a Check Register data set for the bank's positive pay file.",
    Category = "Finance",
    Dependencies =
    [
        BankingConstants.Features.Banking,
        AddressConstants.Feature.ModuleId,
    ]
)]

[assembly: Feature(
    Id = DisbursementsConstants.Features.Disbursements,
    Name = "Disbursements",
    Description = "Money the business sends out, for any module that pays people or businesses: disbursements recorded once by a stable key, batches released through a provider (a printed check when Checks is on, or paid outside the system), returns, a Disbursements data set, recipe and deployment steps and workflow activities.",
    Category = "Finance",
    Dependencies =
    [
        BankingConstants.Features.Banking,
    ]
)]

[assembly: Feature(
    Id = AchOriginationConstants.Features.AchOrigination,
    Name = "ACH Origination",
    Description = "What any module needs to send and collect US dollars by ACH bank file: originators with the values the bank gave the business, limits and return rate alerts, a record of every bank file with a guard against sending one twice, the bank's returns and notices of change matched to the payments, a return rate report, recipe and deployment steps and workflow activities.",
    Category = "Finance",
    Dependencies =
    [
        BankingConstants.Features.Banking,
    ]
)]

[assembly: Feature(
    Id = DisbursementsConstants.Features.DirectDeposit,
    Name = "Direct Deposit",
    Description = "Sends disbursements to US dollar bank accounts by ACH: a bank file in the Nacha format, the bank's return and change files, payee accounts verified with test entries (prenotes), and the Read a disbursement batch file step for Data Pipelines so a pipeline delivers the files.",
    Category = "Finance",
    Dependencies =
    [
        AchOriginationConstants.Features.AchOrigination,
        DisbursementsConstants.Features.Disbursements,
    ]
)]

[assembly: Feature(
    Id = EftOriginationConstants.Features.EftOrigination,
    Name = "EFT Origination",
    Description = "What any module needs to move money by EFT (electronic funds transfer) bank file: originators with the values the bank gave the business, limits, file numbers and test files. With Disbursements on, batches are sent as EFT files. Canada (CPA 005) is the first supported format; other countries' formats come as further providers.",
    Category = "Finance",
    Dependencies =
    [
        BankingConstants.Features.Banking,
    ]
)]

[assembly: Feature(
    Id = BankDebitsConstants.Features.BankDebits,
    Name = "Bank Debits",
    Description = "Collects money from customers' US bank accounts by ACH debit: only from a verified account and within an active payment authorization, once per payment, in bank files with limits, cleared after a hold, with returns presented again, sent for review or ending the authorization by return code, and accounts checked by two small deposits.",
    Category = "Finance",
    Dependencies =
    [
        DisbursementsConstants.Features.DirectDeposit,
        PaymentAuthorizationsConstants.Features.PaymentAuthorizations,
    ]
)]
