using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Banking;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Plaid;
using CrestApps.OrchardCore.Webhooks;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Plaid",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = PlaidConstants.Features.Plaid,
    Name = "Plaid Bank Account Linking",
    Description = "Instant bank account verification with Plaid: a person signs in to their bank in Plaid Link, picks the account, and the bank account is saved with the bank's own numbers and verified at once. The Plaid secret stays in Orchard Secrets.",
    Category = "Finance",
    Dependencies =
    [
        BankingConstants.Features.Banking,
        OrchardCoreFeatureIds.Secrets,
        WebhooksConstants.Feature.ProviderInbox,
    ]
)]

[assembly: Feature(
    Id = PlaidConstants.Features.Transfer,
    Name = "Plaid Transfer",
    Description = "Sends ACH disbursements, such as net pay, straight to each payee's bank through Plaid Transfer, instead of a bank file to download and upload. Settlements and returns come back through Plaid's webhook and a timer. Another way to send ACH next to the bank file; more providers can be added the same way.",
    Category = "Finance",
    Dependencies =
    [
        PlaidConstants.Features.Plaid,
        DisbursementsConstants.Features.Disbursements,
        OrchardCoreFeatureIds.Jobs,
    ]
)]
