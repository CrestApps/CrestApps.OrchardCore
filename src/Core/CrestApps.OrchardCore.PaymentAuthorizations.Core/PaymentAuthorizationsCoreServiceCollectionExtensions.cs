using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.PaymentAuthorizations;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.FollowUps;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Signatures.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Localization;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the Payment Authorizations services.
/// </summary>
public static class PaymentAuthorizationsCoreServiceCollectionExtensions
{
    /// <summary>
    /// Adds the authorizations: their stores, the service, the texts, the built-in rails, the queue of observers, the
    /// signature observer and the retention policy.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPaymentAuthorizationsCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddPartyDirectory();
        services.AddPartyMembership();
        services.AddPartyBillingProfiles();
        services.AddMoneyFormatter();
        services.TryAddScoped<SiteCalendar>();
        services.TryAddScoped<PaymentAuthorizationDescriptions>();
        services.TryAddScoped<PaymentAuthorizationStore>();
        services.TryAddScoped<PaymentAuthorizationUseStore>();
        services.TryAddScoped<PaymentAuthorizationAuditStore>();
        services.TryAddScoped<PaymentAuthorizationRetention>();
        services.TryAddScoped<PaymentAuthorizationMaintenance>();
        services.TryAddScoped<IPaymentAuthorizationTextService, DefaultPaymentAuthorizationTextService>();
        services.TryAddScoped<DefaultPaymentAuthorizationService>();
        services.TryAddScoped<IPaymentAuthorizationService>(serviceProvider => serviceProvider.GetRequiredService<DefaultPaymentAuthorizationService>());

        services.AddPaymentAuthorizationRail(
            PaymentAuthorizationsConstants.Rails.BankDebit,
            LocalizationSource.Create("Bank debit", typeof(PaymentAuthorizationsCoreServiceCollectionExtensions)),
            PaymentAuthorizationDefaultTexts.BankDebit,
            PaymentAuthorizationDefaultTexts.BankDebitVersion);
        services.AddPaymentAuthorizationRail(
            PaymentAuthorizationsConstants.Rails.Card,
            LocalizationSource.Create("Card", typeof(PaymentAuthorizationsCoreServiceCollectionExtensions)),
            PaymentAuthorizationDefaultTexts.Card,
            PaymentAuthorizationDefaultTexts.CardVersion);

        services.AddLeasedWorkQueue<PaymentAuthorizationWork>(options =>
        {
            options.CollectionName = PaymentAuthorizationWork.CollectionName;
            options.MaxAttempts = PaymentAuthorizationWork.MaxAttempts;
            options.RemoveCompletedItems = true;
        });
        services.AddLeasedWorkRunner<PaymentAuthorizationWork, PaymentAuthorizationWorkHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ISignatureObserver, PaymentAuthorizationSignatureObserver>());
        services.AddRetentionPolicy<PaymentAuthorizationRetentionPolicy>();
        services.AddPersonalDataContributor<PaymentAuthorizationPersonalDataContributor>();

        return services;
    }
}
