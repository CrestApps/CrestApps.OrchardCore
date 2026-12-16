using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Agreements.Billing;

/// <summary>
/// The Agreements Billing bridge feature (plan M09 J).
/// </summary>
[Feature(AgreementsConstants.Features.Billing)]
public sealed class BillingStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<AgreementBillingService>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementObserver, AgreementBillingObserver>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementTopUpCharger, AgreementTopUpBillableCharger>());
        services.AddEstimateConversionTarget<AgreementEstimateConversionTarget>();
        services.AddInvoiceGroupingPolicy<AgreementInvoiceGroupingPolicy>();
        services.AddBillableItemSource(
            AgreementBillingService.SourceType,
            LocalizationSource.Create<BillingStartup>("Agreements"),
            LocalizationSource.Create<BillingStartup>("Agreements (recurring lines, overage, milestones and top-ups)"));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<CrestApps.OrchardCore.Agreements.Core.Services.IAgreementProfitabilitySource, AgreementBillingProfitabilitySource>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBackgroundTask, AgreementBillingBackgroundTask>());
    }
}

/// <summary>
/// Keeps an agreement's recurring plan in step when its state changes, it is renewed, or an active agreement's lines
/// change. The sync runs after the request's work is saved, on the agreement read again: it saves the agreement and
/// commits, and doing that inside the lifecycle's own unit of work would detach the agreement the lifecycle saves next,
/// which then stores it twice.
/// </summary>
internal sealed class AgreementBillingObserver : IAgreementObserver
{
    public Task OnExpiringAsync(Agreement agreement, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task OnHoursUsedAsync(Agreement agreement, int percent, AgreementBalance balance, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task OnStatusChangedAsync(Agreement agreement, AgreementStatus from, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        AgreementBillingSync.Defer(agreement.ItemId);

        return Task.CompletedTask;
    }

    public Task OnRenewedAsync(Agreement agreement, Agreement renewal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(renewal);

        AgreementBillingSync.Defer(renewal.ItemId);

        return Task.CompletedTask;
    }

    public Task OnUpdatedAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (agreement.Status == AgreementStatus.Active && agreement.Additions is { Count: > 0 })
        {
            AgreementBillingSync.Defer(agreement.ItemId);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Syncs an agreement's recurring plan once the current request's work is saved, in a scope of its own.
/// </summary>
internal static class AgreementBillingSync
{
    public static void Defer(string agreementId)
        => ShellScope.AddDeferredTask(async scope =>
        {
            if (await scope.ServiceProvider.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId) is { } agreement)
            {
                await scope.ServiceProvider.GetRequiredService<AgreementBillingService>().SyncAsync(agreement);
            }
        });
}

/// <summary>
/// Each hour, refreshes the quantities of the recurring plans of active agreements due today and runs them, and posts
/// their overage and due milestones as billable items.
/// </summary>
[BackgroundTask(
    Title = "Agreements Billing",
    Schedule = "25 * * * *",
    Description = "Runs agreements' recurring plans with the quantities of the day, and posts overage and due milestones as billable items.",
    LockTimeout = 1_000,
    LockExpiration = 900_000)]
public sealed class AgreementBillingBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public async Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var session = serviceProvider.GetRequiredService<ISession>();
        var billing = serviceProvider.GetRequiredService<AgreementBillingService>();
        var clock = serviceProvider.GetRequiredService<IClock>();
        var logger = serviceProvider.GetRequiredService<ILogger<AgreementBillingBackgroundTask>>();
        var active = nameof(AgreementStatus.Active);
        var ids = (await session.QueryIndex<AgreementIndex>(index => index.Status == active, collection: AgreementsConstants.CollectionName).ListAsync(cancellationToken))
            .Select(index => index.ItemId)
            .ToList();

        foreach (var id in ids)
        {
            try
            {
                await billing.RunAsync(id, DateOnly.FromDateTime(clock.UtcNow), cancellationToken);
                await billing.PostBillableAsync(id, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "The billing of the agreement {AgreementId} failed.", id);
            }
        }
    }
}
