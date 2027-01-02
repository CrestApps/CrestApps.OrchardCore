using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Attachments;
using CrestApps.OrchardCore.ExchangeRates;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Resources;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Expenses",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = ExpensesConstants.Features.Expenses,
    Name = "Expenses",
    Description = "Business expenses: expense categories, policies and mileage rates; expense reports people write under My Work > Expenses with receipts, currency converted on the expense's day, policy findings and duplicate warnings; approval (through Approvals when it is on, with a stage for policy exceptions); Content > Expenses for those who approve and reimburse; project actuals, reimbursement pay inputs for Payroll and a reimbursement export.",
    Category = "Commerce",
    Dependencies =
    [
        AttachmentsConstants.Features.Attachments,
        ExchangeRatesConstants.Features.Area,
        ResourcesConstants.Feature.Area,
    ]
)]

[assembly: Feature(
    Id = ExpensesConstants.Features.Billing,
    Name = "Expense Billing",
    Description = "Bills approved rebillable expenses on to customers: each becomes a billable item, once, at cost plus the agreement's expense markup, decided in billing review like the rest.",
    Category = "Commerce",
    Dependencies =
    [
        ExpensesConstants.Features.Expenses,
        InvoicingConstants.Features.Billing,
    ]
)]
