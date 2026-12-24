using CrestApps.OrchardCore.Core.Emails;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.MailingLists.Core.Emails;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Extensions;
using OrchardCore.Environment.Shell;
using YesSql;

namespace CrestApps.OrchardCore.ContactCenter.FeatureActivationTests;

/// <summary>
/// Tickets and Mailing Lists both send through the templated e-mail outbox. Orchard Core keeps one map of types to
/// features for the whole host, and a data migration may belong to one feature only. When each of them registered the
/// outbox, its migration belonged to whichever started first, so a tenant where the other one started first (Mailing
/// Lists enabled next to Tickets, or on another tenant) could not be built and answered every request with a 500.
/// </summary>
public sealed class TemplatedEmailOutboxFeatureActivationTests
{
    [Fact]
    public async Task MailingListsOnOneTenant_AndTicketsOnAnother_BothRun_AndTheOutboxMigrationHasOneFeature()
    {
        // Arrange
        await using var host = await ContactCenterFeatureActivationHost.StartAsync();
        var tickets = await host.CreateTenantAsync(Profile("tickets", TicketsConstants.Features.Tickets));
        await host.ActivateTenantAsync(tickets);

        // Act
        var mailingLists = await host.CreateTenantAsync(
            Profile("mailing-lists", MailingListsConstants.Features.MailingLists));
        await host.ActivateTenantAsync(mailingLists);

        // Assert
        Assert.Equal(TemplatedEmailOutboxConstants.Feature, await GetOutboxMigrationFeatureAsync(host, tickets));
        Assert.Equal(TemplatedEmailOutboxConstants.Feature, await GetOutboxMigrationFeatureAsync(host, mailingLists));
        Assert.Equal(0, await CountOutboxEmailsAsync(host, tickets));
        Assert.Equal(0, await CountOutboxEmailsAsync(host, mailingLists));
        await ResolveAsync<TicketEmailOutbox>(host, tickets);
        await ResolveAsync<IMailingListEmails>(host, mailingLists);
    }

    [Fact]
    public async Task EnablingMailingLists_OnATenantWithTickets_KeepsTheTenantRunning()
    {
        // Arrange
        await using var host = await ContactCenterFeatureActivationHost.StartAsync();
        var tenant = await host.CreateTenantAsync(
            Profile("tickets-then-mailing-lists", TicketsConstants.Features.Tickets));
        await host.ActivateTenantAsync(tenant);

        // Act
        await host.ExecuteInTenantScopeAsync(tenant, async services =>
        {
            var featureManager = services.GetRequiredService<IShellFeaturesManager>();
            var available = await featureManager.GetAvailableFeaturesAsync();

            await featureManager.EnableFeaturesAsync(
                available.Where(feature => feature.Id == MailingListsConstants.Features.MailingLists),
                force: true);
        });

        await host.ActivateTenantAsync(tenant);

        // Assert
        var enabled = await host.ExecuteInTenantScopeAsync(tenant, async services =>
        {
            var features = await services.GetRequiredService<IShellFeaturesManager>().GetEnabledFeaturesAsync();

            return features.Select(feature => feature.Id).ToArray();
        });

        Assert.Contains(MailingListsConstants.Features.MailingLists, enabled);
        Assert.Contains(TicketsConstants.Features.Tickets, enabled);
        Assert.Contains(TemplatedEmailOutboxConstants.Feature, enabled);
        Assert.Equal(TemplatedEmailOutboxConstants.Feature, await GetOutboxMigrationFeatureAsync(host, tenant));
        Assert.Equal(0, await CountOutboxEmailsAsync(host, tenant));
        await ResolveAsync<TicketEmailOutbox>(host, tenant);
        await ResolveAsync<IMailingListEmails>(host, tenant);
    }

    /// <summary>
    /// Returns the one feature the host's map gives the outbox's migration; a second feature fails the test.
    /// </summary>
    private static Task<string> GetOutboxMigrationFeatureAsync(
        ContactCenterFeatureActivationHost host,
        ContactCenterTenant tenant)
        => host.ExecuteInTenantScopeAsync(tenant, services =>
        {
            var features = services.GetRequiredService<ITypeFeatureProvider>()
                .GetFeaturesForDependency(typeof(TemplatedEmailOutboxMigrations));

            return Task.FromResult(Assert.Single(features).Id);
        });

    /// <summary>
    /// Counts the outbox's e-mails, which reads its index table, so a tenant whose outbox migration never ran fails.
    /// </summary>
    private static Task<int> CountOutboxEmailsAsync(ContactCenterFeatureActivationHost host, ContactCenterTenant tenant)
        => host.ExecuteInTenantScopeAsync(tenant, services => services.GetRequiredService<ISession>()
            .QueryIndex<TemplatedEmailOutboxIndex>(collection: TemplatedEmailOutboxStorage.CollectionName)
            .CountAsync());

    /// <summary>
    /// Builds the service a feature sends its e-mails with, which needs the outbox the E-mail Outbox feature registers
    /// now that Tickets and Mailing Lists no longer register it themselves.
    /// </summary>
    private static Task ResolveAsync<TService>(ContactCenterFeatureActivationHost host, ContactCenterTenant tenant)
        where TService : notnull
        => host.ExecuteInTenantScopeAsync(tenant, services =>
        {
            Assert.NotNull(services.GetRequiredService<TService>());

            return Task.CompletedTask;
        });

    private static ContactCenterTenantProfile Profile(string id, params string[] features)
        => new()
        {
            Id = id,
            ProviderProfile = "none",
            Features = features,
        };
}
