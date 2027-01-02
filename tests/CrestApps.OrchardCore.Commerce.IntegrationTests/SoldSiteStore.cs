using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// Makes the Default tenant of a test host a store that sells sites on a prefix of its own address: a plan with a setup
/// recipe and a feature profile, paid for with the test provider or with Pay Later. The site tests and the browser journeys
/// share it.
/// </summary>
internal static class SoldSiteStore
{
    /// <summary>
    /// The plan that sells a site.
    /// </summary>
    public const string PlanId = "soldsiteplan00000000000001";

    /// <summary>
    /// A cheaper plan of the same group, with room for one user.
    /// </summary>
    public const string LightPlanId = "soldsiteplan00000000000002";

    /// <summary>
    /// A dearer plan of the same group, with room for fifty users.
    /// </summary>
    public const string PlusPlanId = "soldsiteplan00000000000003";

    /// <summary>
    /// The features the store needs.
    /// </summary>
    public static readonly string[] Features =
    [
        CheckoutConstants.Features.TestProvider,
        SubscriptionConstants.Features.Tenants,
        "OrchardCore.Tenants.FeatureProfiles",
        "CrestApps.OrchardCore.PayLater",
    ];

    /// <summary>
    /// Adds the plan, its feature profile and the onboarding settings. The features are enabled first.
    /// </summary>
    /// <param name="host">The host.</param>
    public static async Task SeedAsync(OrchardTestHost host)
    {
        await SeedFeatureProfileAsync(host);
        await SeedPlanAsync(host, ShellSettings.DefaultShellName);
    }

    /// <summary>
    /// Adds the feature profile of the sites that are sold, which only the Default tenant can have.
    /// </summary>
    /// <param name="host">The host.</param>
    public static Task SeedFeatureProfileAsync(OrchardTestHost host)
        => host.RunRecipeAsync(ShellSettings.DefaultShellName, JsonNode.Parse(
        """
        {
          "name": "SoldSiteProfile",
          "steps": [
            { "name": "FeatureProfiles", "FeatureProfiles": { "sold-site": { "Id": "sold-site", "Name": "Sold site", "FeatureRules": [ { "Rule": "Exclude", "Expression": "OrchardCore.Tenants*" } ] } } }
          ]
        }
        """).AsObject());

    /// <summary>
    /// Adds the plan and the onboarding settings to the tenant that sells sites.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="storeName">The name of that tenant.</param>
    public static Task SeedPlanAsync(OrchardTestHost host, string storeName)
        => host.RunRecipeAsync(storeName, JsonNode.Parse(
        $$"""
        {
          "name": "SoldSites",
          "steps": [
            { "name": "Settings", "SubscriptionOnboardingSettings": { "AllowPrefixOnStoreHost": true }, "PayLaterSettings": { "Enabled": true } },
            {
              "name": "ContentDefinition",
              "ContentTypes": [
                {
                  "Name": "SitePlan",
                  "DisplayName": "Site plan",
                  "Settings": { "ContentTypeSettings": { "Creatable": true, "Listable": true, "Stereotype": "Subscription" } },
                  "ContentTypePartDefinitionRecords": [
                    { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} },
                    { "PartName": "ProductPart", "Name": "ProductPart", "Settings": {} },
                    { "PartName": "SubscriptionPart", "Name": "SubscriptionPart", "Settings": {} },
                    { "PartName": "TenantOnboardingPart", "Name": "TenantOnboardingPart", "Settings": {} }
                  ]
                }
              ],
              "ContentParts": []
            },
            {
              "name": "content",
              "data": [
                {
                  "ContentType": "SitePlan", "ContentItemId": "{{PlanId}}", "ContentItemVersionId": "soldsiteplanversion0000001", "DisplayText": "Hosted site", "Latest": true, "Published": true,
                  "TitlePart": { "Title": "Hosted site" },
                  "ProductPart": { "Price": 29.0, "Currency": "USD" },
                  "SubscriptionPart": { "BillingDuration": 1, "DurationType": "Month", "PlanGroup": "Hosted sites" },
                  "TenantOnboardingPart": { "RecipeName": "{{OrchardTestHost.BlankRecipe}}", "FeatureProfile": "sold-site" }
                }
              ]
            }
          ]
        }
        """).AsObject());

    /// <summary>
    /// Adds the plans a subscriber can change to.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="storeName">The name of the tenant that sells the sites.</param>
    public static Task SeedOtherPlansAsync(OrchardTestHost host, string storeName = ShellSettings.DefaultShellName)
        => host.RunRecipeAsync(storeName, JsonNode.Parse(
        $$"""
        {
          "name": "OtherPlans",
          "steps": [
            {
              "name": "content",
              "data": [
                {
                  "ContentType": "SitePlan", "ContentItemId": "{{LightPlanId}}", "ContentItemVersionId": "soldsiteplanversion0000002", "DisplayText": "Hosted site light", "Latest": true, "Published": true,
                  "TitlePart": { "Title": "Hosted site light" },
                  "ProductPart": { "Price": 9.0, "Currency": "USD" },
                  "SubscriptionPart": { "BillingDuration": 1, "DurationType": "Month", "PlanGroup": "Hosted sites", "Sort": 1 },
                  "TenantOnboardingPart": { "RecipeName": "{{OrchardTestHost.BlankRecipe}}", "FeatureProfile": "sold-site", "Limits": { "Staff": 1 } }
                },
                {
                  "ContentType": "SitePlan", "ContentItemId": "{{PlusPlanId}}", "ContentItemVersionId": "soldsiteplanversion0000003", "DisplayText": "Hosted site plus", "Latest": true, "Published": true,
                  "TitlePart": { "Title": "Hosted site plus" },
                  "ProductPart": { "Price": 59.0, "Currency": "USD" },
                  "SubscriptionPart": { "BillingDuration": 1, "DurationType": "Month", "PlanGroup": "Hosted sites", "Sort": 3 },
                  "TenantOnboardingPart": { "RecipeName": "{{OrchardTestHost.BlankRecipe}}", "FeatureProfile": "sold-site", "Limits": { "Staff": 50 } }
                }
              ]
            }
          ]
        }
        """).AsObject());

    /// <summary>
    /// Runs the task that finishes changes of plan, once.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="storeName">The name of the tenant that sells the sites.</param>
    public static Task RunPlanChangesAsync(OrchardTestHost host, string storeName = ShellSettings.DefaultShellName)
        => host.InTenantAsync(storeName, services => services.GetServices<IBackgroundTask>().Single(task => task.GetType().Name == "SubscriptionPlanChangeBackgroundTask")
            .DoWorkAsync(services, TestContext.Current.CancellationToken));

    /// <summary>
    /// Runs the task that builds the sites that were paid for, once.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="storeName">The name of the tenant that sells the sites.</param>
    public static Task RunProvisioningAsync(OrchardTestHost host, string storeName = ShellSettings.DefaultShellName)
        => host.InTenantAsync(storeName, services => services.GetServices<IBackgroundTask>().Single(task => task.GetType().Name == "TenantProvisioningBackgroundTask")
            .DoWorkAsync(services, TestContext.Current.CancellationToken));

    /// <summary>
    /// Puts the job of a created site and its subscription back to how they were while the site was being set up, and makes
    /// the job due: what is left when the process dies before the job is saved.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="bought">The job, as it was before it ran.</param>
    /// <param name="attempts">How many attempts the job had.</param>
    /// <param name="keepEntitlement">Whether the subscription keeps naming the site, as the defect of issue 1808 left it.</param>
    public static Task ForgetSiteAsync(OrchardTestHost host, TenantProvisioningJob bought, int attempts = 1, bool keepEntitlement = false)
        => host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var jobs = services.GetRequiredService<ITenantProvisioningJobStore>();
            var job = await jobs.FindByIdAsync(bought.ItemId, cancellationToken);

            job.Status = TenantProvisioningStatus.Running;
            job.AttemptCount = attempts;
            job.CompletedUtc = null;
            job.SiteUrl = null;
            job.NextAttemptUtc = null;
            job.ProtectedAdminPassword = bought.ProtectedAdminPassword;
            await jobs.UpdateAsync(job, cancellationToken);

            if (keepEntitlement)
            {
                return;
            }

            var subscriptions = services.GetRequiredService<ISubscriptionManager>();
            var subscription = await subscriptions.FindByIdAsync(job.SubscriptionId, cancellationToken);

            subscription.Entitlements.Clear();
            await subscriptions.UpdateAsync(subscription, cancellationToken: cancellationToken);
        });

    /// <summary>
    /// Reserves a prefix, as the store's owner can on the 'Tenant onboarding' tab, so a site bought on it before is refused.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="prefix">The prefix.</param>
    public static Task ReservePrefixAsync(OrchardTestHost host, string prefix)
        => host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            var settings = site.GetOrCreate<SubscriptionOnboardingSettings>();

            settings.ReservedPrefixes = [.. settings.ReservedPrefixes ?? SubscriptionOnboardingSettings.DefaultReservedPrefixes, prefix];
            site.Put(settings);

            await siteService.UpdateSiteSettingsAsync(site);
        });

    /// <summary>
    /// Marks what a site bought with Pay Later costs as paid without telling anybody, which is what a payment recorded while
    /// the Sites feature is off leaves: the job goes on waiting for it.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="bought">The site's job.</param>
    /// <param name="storeName">The name of the tenant that sells the sites.</param>
    public static Task PayUnnoticedAsync(OrchardTestHost host, TenantProvisioningJob bought, string storeName = ShellSettings.DefaultShellName)
        => host.InTenantAsync(storeName, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var transactions = services.GetRequiredService<ITransactionStore>();
            var balance = Assert.Single(await transactions.GetByCheckoutSessionAsync(bought.CheckoutSessionId, cancellationToken));

            balance.AmountPaid = balance.TotalAmount;
            balance.Status = TransactionStatus.Paid;
            await transactions.UpdateAsync(balance, cancellationToken);
        });

    /// <summary>
    /// Makes a job due, whatever its back-off says.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="jobId">The job's id.</param>
    public static Task MakeDueAsync(OrchardTestHost host, string jobId)
        => host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var jobs = services.GetRequiredService<ITenantProvisioningJobStore>();
            var job = await jobs.FindByIdAsync(jobId, TestContext.Current.CancellationToken);

            job.NextAttemptUtc = null;
            await jobs.UpdateAsync(job, TestContext.Current.CancellationToken);
        });

    /// <summary>
    /// Makes the store's database refuse to commit anything that changes a subscription, or accept it again: a foreign key
    /// that is only checked at the commit is broken by every such change.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="refused">Whether the commits are refused.</param>
    public static Task RefuseSubscriptionChangesAsync(OrchardTestHost host, bool refused)
        => host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            await using var connection = services.GetRequiredService<IDbConnectionAccessor>().CreateConnection();
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = refused
                ? """
                CREATE TABLE RefusedParent (Id INTEGER PRIMARY KEY);
                CREATE TABLE RefusedChild (Id INTEGER REFERENCES RefusedParent (Id) DEFERRABLE INITIALLY DEFERRED);
                CREATE TRIGGER RefuseSubscriptionChanges AFTER UPDATE ON "Subscription_Document" BEGIN INSERT INTO RefusedChild VALUES (1); END;
                """
                : "DROP TRIGGER RefuseSubscriptionChanges; DROP TABLE RefusedChild; DROP TABLE RefusedParent;";
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        });

    /// <summary>
    /// Takes away what shows that the job's own setup finished the site: the site names the job that saved it and no more,
    /// as the sites sold before that was recorded, and those a person finished in the setup wizard, do.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="siteName">The site's name.</param>
    public static Task RemoveSetUpMarkAsync(OrchardTestHost host, string siteName)
    {
        var site = host.GetSettings(siteName);
        site[SubscriptionConstants.SetUpByJobSetting] = null;

        return host.ShellHost.UpdateShellSettingsAsync(site);
    }
}
