using CrestApps.Core.Services;
using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Handlers;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core;

/// <summary>
/// Registers the services of bank debits.
/// </summary>
public static class BankDebitsCoreServiceCollectionExtensions
{
    /// <summary>
    /// Adds the bank debits, the bank files that collect them, and the check of accounts by small deposits.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static IServiceCollection AddBankDebitsCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddAchCore();
        services.TryAddScoped<IBankDebitStore, BankDebitStore>();
        services.TryAddScoped<IBankAccountCheckStore, BankAccountCheckStore>();
        services.TryAddScoped<BankDebitRules>();
        services.TryAddScoped<BankDebitChanges>();
        services.TryAddScoped<BankDebitTransmissions>();
        services.TryAddScoped<IBankDebitService, BankDebitService>();
        services.TryAddScoped<IBankAccountCheckService, BankAccountCheckService>();

        services.AddLeasedWorkQueue<BankDebitWork>(options =>
        {
            options.CollectionName = BankDebitsConstants.WorkCollectionName;
            options.MaxAttempts = BankDebitWork.MaxAttempts;
            options.RemoveCompletedItems = true;
        });
        services.AddLeasedWorkRunner<BankDebitWork, BankDebitWorkHandler>();

        services.AddBankDebitProvider<NachaBankDebitProvider>();
        services.AddBankDebitObserver<BankDebitReturnObserver>();
        services.AddAchEntryHandler<BankDebitAchEntryHandler>();
        services.AddAchOriginationObserver<BankDebitFileObserver>();
        services.AddPaymentAuthorizationObserver<BankDebitAuthorizationObserver>();
        services.AddBankAccountObserver<BankDebitAccountObserver>();
        services.AddBankAccountUsage<BankDebitAccountUsage>();
        services.AddBankAccountVerifier<SmallDepositsVerifier>();
        services.AddDisbursementObserver<SmallDepositsObserver>();

        return services;
    }
}
