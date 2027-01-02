using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Registers the notices several of Payroll's startups share.
/// </summary>
internal static class PayrollNotificationServiceCollectionExtensions
{
    /// <summary>
    /// Registers what tells a person that the bank returned a deposit of their pay, once however many startups call it.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPayrollDirectDepositNotifications(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(service => service.ServiceType == typeof(DepositNotificationsMarker)))
        {
            return services;
        }

        services.AddSingleton<DepositNotificationsMarker>();
        services.AddNotificationType(
            PayrollConstants.DepositReturnedNotificationType,
            LocalizationSource.Create<DirectDepositNotificationsStartup>("Deposit of pay returned"),
            type => type.Description = LocalizationSource.Create<DirectDepositNotificationsStartup>("When the bank returns a deposit of your pay."));
        services.AddDisbursementObserver<DepositReturnedNotificationObserver>();

        return services;
    }

    private sealed class DepositNotificationsMarker;
}
