using System.Diagnostics;
using CrestApps.OrchardCore.Roles.Core;
using CrestApps.OrchardCore.Roles.Core.Indexes;
using CrestApps.OrchardCore.Roles.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Documents;
using OrchardCore.Locking.Distributed;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.ContactCenter.FeatureActivationTests;

/// <summary>
/// On a real tenant, a content type whose restriction changes has its items indexed right after it is saved, and the step
/// that goes on with them when the site stops is asked for in the same transaction (#1800).
/// </summary>
public sealed class ContentAccessReindexRequestTests
{
    private const string ContentType = "Policy";
    private const string Step = "ContentAccessControl.RestrictedTypes";

    // The background task saves the list of pending steps every minute, so the request must not lose the type when that
    // happens while it is being changed, such as by a long recipe.
    [Fact]
    public async Task RestrictingAType_IndexesItsItems_AlsoWhenThePendingStepsAreSavedMeanwhile()
    {
        // Arrange
        await using var host = await ContactCenterFeatureActivationHost.StartAsync();
        var tenant = await CreateTenantAsync(host);

        // Act
        await host.ExecuteInTenantScopeAsync(tenant, async services =>
        {
            await RestrictAsync(services);
            await host.ExecuteInTenantScopeAsync(tenant, other => other.GetRequiredService<ResumableSteps>().RequestAsync("Another.Step"));
        });

        // Assert
        var (restricted, pending, rows) = await ReadAsync(host, tenant);
        Assert.True(restricted);
        Assert.Contains("Another.Step", pending);
        Assert.Contains(Step, pending);
        Assert.Equal(3, rows);
    }

    // Two of them would index the items at once, one perhaps for the restriction before.
    [Fact]
    public async Task RestrictingAType_WaitsForWhatIsIndexingItsItemsAlready()
    {
        // Arrange: the lock ends by itself after two seconds.
        await using var host = await ContactCenterFeatureActivationHost.StartAsync();
        var tenant = await CreateTenantAsync(host);
        var started = Stopwatch.GetTimestamp();

        // Act
        await host.ExecuteInTenantScopeAsync(tenant, async services =>
        {
            await services.GetRequiredService<IDistributedLock>().AcquireLockAsync(Step + "|" + ContentType, TimeSpan.FromSeconds(2));
            await RestrictAsync(services);
        });

        // Assert
        var (_, _, rows) = await ReadAsync(host, tenant);
        Assert.InRange(Stopwatch.GetElapsedTime(started), TimeSpan.FromSeconds(1.5), TimeSpan.MaxValue);
        Assert.Equal(3, rows);
    }

    // The Knowledge Base feature's migration restricts its article type while the tenant is being activated, and the tenant
    // isn't active until the tasks of that request are done.
    [Fact]
    public async Task RestrictingAType_WhileTheTenantIsActivated_LetsItStart()
    {
        // Arrange
        await using var host = await ContactCenterFeatureActivationHost.StartAsync();

        // Act
        var tenant = await host.CreateTenantAsync(new ContactCenterTenantProfile
        {
            Id = "content-access-activation",
            ProviderProfile = "none",
            Features = ["CrestApps.OrchardCore.KnowledgeBase"],
        }).WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);

        // Assert
        var type = await host.ExecuteInTenantScopeAsync(tenant, services => services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync("KnowledgeArticle"));
        Assert.Contains(type.Parts, part => part.PartDefinition.Name == nameof(RolePickerPart) && part.GetSettings<RolePickerPartContentAccessControlSettings>().IsContentRestricted);
    }

    [Fact]
    public async Task ARestrictionThatIsNotSaved_AsksForNothing()
    {
        // Arrange
        await using var host = await ContactCenterFeatureActivationHost.StartAsync();
        var tenant = await CreateTenantAsync(host);

        // Act
        var exception = await Assert.ThrowsAsync<TimeoutException>(() => host.ExecuteInTenantScopeAsync(tenant, async services =>
        {
            await RestrictAsync(services);

            throw new TimeoutException("The recipe step failed.");
        }));

        // Assert
        var (restricted, pending, rows) = await ReadAsync(host, tenant);
        Assert.Equal("The recipe step failed.", exception.Message);
        Assert.False(restricted);
        Assert.DoesNotContain(Step, pending);
        Assert.Equal(0, rows);
    }

    private static Task RestrictAsync(IServiceProvider services)
        => services.GetRequiredService<IContentDefinitionManager>().AlterTypeDefinitionAsync(ContentType, type => type
            .WithPart(nameof(RolePickerPart), part => part.WithSettings(new RolePickerPartContentAccessControlSettings { IsContentRestricted = true })));

    // A tenant with three published items of a type that doesn't restrict them.
    private static async Task<ContactCenterTenant> CreateTenantAsync(ContactCenterFeatureActivationHost host)
    {
        var tenant = await host.CreateTenantAsync(new ContactCenterTenantProfile
        {
            Id = "content-access-reindex",
            ProviderProfile = "none",
            Features = [ContentAccessControlConstants.Feature],
        });

        await host.ExecuteInTenantScopeAsync(tenant, services => services.GetRequiredService<IContentDefinitionManager>()
            .AlterTypeDefinitionAsync(ContentType, type => type.WithPart(nameof(RolePickerPart))));
        await host.ExecuteInTenantScopeAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IContentManager>();

            for (var i = 0; i < 3; i++)
            {
                var item = await manager.NewAsync(ContentType);
                item.Alter<RolePickerPart>(part => part.RoleNames = ["Editor"]);
                await manager.CreateAsync(item, VersionOptions.Published);
            }
        });

        return tenant;
    }

    private static Task<(bool Restricted, string[] Pending, int Rows)> ReadAsync(ContactCenterFeatureActivationHost host, ContactCenterTenant tenant)
        => host.ExecuteInTenantScopeAsync(tenant, async services =>
        {
            var definition = await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(ContentType);
            var steps = await services.GetRequiredService<IDocumentManager<ResumableStepsDocument>>().GetOrCreateImmutableAsync();

            return (
                definition.Parts.Single(part => part.Name == nameof(RolePickerPart)).GetSettings<RolePickerPartContentAccessControlSettings>().IsContentRestricted,
                steps.Pending.Keys.ToArray(),
                await services.GetRequiredService<ISession>().QueryIndex<ContentAccessRoleIndex>().CountAsync(TestContext.Current.CancellationToken));
        });
}
