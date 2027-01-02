using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Subscriptions.Handlers;

/// <summary>
/// Has the subscriber told by e-mail that their plan was changed, after the change is saved.
/// </summary>
internal sealed class SubscriptionPlanChangedNoticeHandler : SubscriptionLifecycleHandlerBase
{
    /// <inheritdoc/>
    public override Task ChangedAsync(SubscriptionLifecycleContext context)
    {
        if (context?.PlanChanged is { } changed)
        {
            var subscriptionId = context.Subscription.ItemId;
            var previousTitle = changed.PreviousTitle;

            ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<SubscriptionPlanChangedNotice>().SendAsync(subscriptionId, previousTitle));
        }

        return Task.CompletedTask;
    }
}
