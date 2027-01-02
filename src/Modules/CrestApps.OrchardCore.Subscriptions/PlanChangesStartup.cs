using CrestApps.OrchardCore.Commerce.Core;
using CrestApps.OrchardCore.Customers.Core;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Handlers;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Subscriptions.Tasks;
using CrestApps.OrchardCore.Users.Core;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions;

/// <summary>
/// Registers changing the plan of a running subscription: what it costs, when it takes effect and what it means for what was
/// bought. What a plan delivers adds its own <see cref="ISubscriptionPlanChangeRule"/>.
/// </summary>
[Feature(SubscriptionConstants.Features.Area)]
public sealed class PlanChangesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRoleGrants();
        services.AddScoped<SubscriptionPlanCatalog>();
        services.AddScoped<SubscriptionPlanBilling>();
        services.AddScoped<ISubscriptionPlanChangeService, SubscriptionPlanChangeService>();
        services.AddScoped<SubscriptionPlanPages>();

        // A change the payment provider gave no answer about, and one that waits for the end of the paid period.
        services.AddLeasedWorkQueue<SubscriptionPlanChangeWork>(options =>
        {
            options.CollectionName = SubscriptionConstants.SubscriptionCollectionName;
            options.MaxAttempts = 50;
            options.RemoveCompletedItems = true;
        });
        services.AddLeasedWorkRunner<SubscriptionPlanChangeWork, SubscriptionPlanChangeWorkHandler>(options =>
        {
            options.MaxPerRun = 50;
            options.Lease = TimeSpan.FromMinutes(5);
            options.Backoff = LeasedWorkBackoff.Exponential(TimeSpan.FromMinutes(2), TimeSpan.FromHours(6));
        });
        services.AddSingleton<IBackgroundTask, SubscriptionPlanChangeBackgroundTask>();

        // The subscriber is told by e-mail once the plan is changed, whoever changed it.
        services.AddCustomersCore();
        services.TryAddScoped<SubscriptionNoticeSender>();
        services.AddScoped<SubscriptionPlanChangedNotice>();
        services.AddScoped<ISubscriptionLifecycleHandler, SubscriptionPlanChangedNoticeHandler>();
        services.AddCommerceEmailSender()
            .AddCommerceEmailKind(SubscriptionEmailKinds.PlanChanged, LocalizationSource.Create<PlanChangesStartup>("Subscription plan changed"), LocalizationSource.Create<PlanChangesStartup>("{{ Subscription }}: the subscription, such as {{ Subscription.Title }}; {{ SubscriberName }}, {{ PreviousPlan }}, {{ Amount }}, {{ NextPayment }} and {{ AccountUrl }}."));
    }
}
