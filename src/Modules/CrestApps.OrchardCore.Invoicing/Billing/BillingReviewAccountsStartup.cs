using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Parties;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Lets an account choose how its work is grouped into invoices, when the Accounts feature is on.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(AccountsConstants.Feature)]
public sealed class BillingReviewAccountsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentDisplayDriver, AccountInvoiceGroupingDisplayDriver>();
        services.AddPartyBillingProfileSource<AccountInvoiceGroupingProfileSource>();
    }
}
