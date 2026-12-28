using CrestApps.OrchardCore.Core.Emails;
using CrestApps.OrchardCore.Emails;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using YesSql.Indexes;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the durable templated email outbox.
/// </summary>
public static class TemplatedEmailOutboxServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ITemplatedEmailOutbox"/> and <see cref="ITemplatedEmailOutboxStore"/>, the outbox's
    /// collection, index provider and migration, the background job that tries again the emails the email service
    /// didn't take, and the retention of sent and given-up emails. Only the E-mail Outbox feature
    /// (<see cref="TemplatedEmailOutboxConstants.Feature"/>) calls it; a feature that sends through the outbox
    /// depends on that feature instead. Orchard Core gives each type one feature in a map the whole host shares and
    /// lets a data migration belong to only one, so a second feature registering the outbox would take down the
    /// tenant that starts it after the first. Calling it twice on one collection still registers the outbox once.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddTemplatedEmailOutbox(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddTemplatedEmails();

        if (services.Any(descriptor => descriptor.ServiceType == typeof(TemplatedEmailOutbox)))
        {
            return services;
        }

        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(TemplatedEmailOutboxStorage.CollectionName));

        services.TryAddScoped<TemplatedEmailOutbox>();
        services.TryAddScoped<ITemplatedEmailOutbox>(serviceProvider => serviceProvider.GetRequiredService<TemplatedEmailOutbox>());
        services.TryAddScoped<ITemplatedEmailOutboxStore, TemplatedEmailOutboxStore>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IIndexProvider, TemplatedEmailOutboxIndexProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IDataMigration, TemplatedEmailOutboxMigrations>());
        services.AddJob<TemplatedEmailOutboxJob>(TemplatedEmailOutboxJob.Name, TemplatedEmailOutboxJob.Describe)
            .ReplaceBackgroundTask(TemplatedEmailOutboxJob.Name, "CrestApps.OrchardCore.Core.Emails.TemplatedEmailOutboxBackgroundTask");
        services.AddRetentionPolicy<TemplatedEmailOutboxRetentionPolicy>();

        return services;
    }

    /// <summary>
    /// Adds an observer of the attempts of the outbox's emails, once however many times it is added.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddTemplatedEmailOutboxObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, ITemplatedEmailOutboxObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITemplatedEmailOutboxObserver, TObserver>());

        return services;
    }
}
