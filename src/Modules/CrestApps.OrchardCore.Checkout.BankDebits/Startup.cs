using CrestApps.OrchardCore.Banking;
using CrestApps.OrchardCore.Banking.BankDebits;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Checkout.BankDebits.Drivers;
using CrestApps.OrchardCore.Checkout.BankDebits.Navigation;
using CrestApps.OrchardCore.Checkout.BankDebits.Services;
using CrestApps.OrchardCore.Checkout.Core.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Parties;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Checkout.BankDebits;

/// <summary>
/// Registers the payment of balances from bank accounts.
/// </summary>
public sealed class Startup : StartupBase
{
    // A debit can wait for a bank file, clear for a week and be presented twice more, so it is no surprise for this long.
    private static readonly TimeSpan _settlingAfter = TimeSpan.FromDays(45);

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // The limit of an authorization and the two deposits post amounts, which bind the same in every culture.
        services.AddInvariantNumberInputs();

        services.AddPartyDirectory();
        services
            .AddAttemptPolicy(CheckoutBankDebitsConstants.AttemptPolicies.AddBankAccount, 20, TimeSpan.FromMinutes(5))
            .AddAttemptPolicy(CheckoutBankDebitsConstants.AttemptPolicies.CheckBankAccount, 20, TimeSpan.FromMinutes(5));

        services.AddScoped<BankPaymentMethods>();
        services.AddScoped<BankDebitPayments>();
        services.AddScoped<BankDebitRefunds>();
        services.AddScoped<BankAuthorizationIssues>();
        services.AddScoped<BankAccountChecks>();

        services.AddScoped<BankDebitPaymentProvider>();
        services.AddScoped<ICheckoutPaymentProvider>(provider => provider.GetRequiredService<BankDebitPaymentProvider>());
        services.AddScoped<ICheckoutPaymentRefundProvider>(provider => provider.GetRequiredService<BankDebitPaymentProvider>());
        services.AddScoped<ICheckoutPaymentMethodSetupProvider>(provider => provider.GetRequiredService<BankDebitPaymentProvider>());
        services.Configure<PaymentResolutionOptions>(options => options.SettlingAfterByProvider.TryAdd(CheckoutBankDebitsConstants.ProviderKey, _settlingAfter));

        services.AddBankAccountObserver<BankPaymentMethodObserver>();
        services.AddBankDebitObserver<BankDebitPaymentObserver>();
        services.AddBankDebitSource<TransactionBankDebitSource>();
        services.AddDisbursementObserver<BankDebitRefundObserver>();
        services.AddJob<BankDebitRefundsJob>(BankDebitRefundsJob.Name, BankDebitRefundsJob.Describe)
            .ReplaceBackgroundTask(BankDebitRefundsJob.Name, "CrestApps.OrchardCore.Checkout.BankDebits.Services.BankDebitRefundsBackgroundTask");
        services.AddJob<BankAccountChecksJob>(BankAccountChecksJob.Name, BankAccountChecksJob.Describe)
            .ReplaceBackgroundTask(BankAccountChecksJob.Name, "CrestApps.OrchardCore.Checkout.BankDebits.Services.BankAccountChecksBackgroundTask");

        services.AddDisplayDriver<CheckoutFlowPaymentMethod, BankDebitPaymentMethodDisplayDriver>();
        services.AddNavigationProvider<PartyBankAccountsAccountMenu>();
    }
}
