using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// Makes the Default tenant of a test host a store that sells sites on a prefix of its own address: a plan with a setup
/// recipe and a feature profile, paid for with the test provider. The site tests and the browser journeys share it.
/// </summary>
internal static class SoldSiteStore
{
    /// <summary>
    /// The plan that sells a site.
    /// </summary>
    public const string PlanId = "soldsiteplan00000000000001";

    /// <summary>
    /// The features the store needs.
    /// </summary>
    public static readonly string[] Features =
    [
        CheckoutConstants.Features.TestProvider,
        SubscriptionConstants.Features.Tenants,
        "OrchardCore.Tenants.FeatureProfiles",
    ];

    /// <summary>
    /// Adds the plan, its feature profile and the onboarding settings. The features are enabled first.
    /// </summary>
    /// <param name="host">The host.</param>
    public static Task SeedAsync(OrchardTestHost host)
        => host.RunRecipeAsync(ShellSettings.DefaultShellName, JsonNode.Parse(
        $$"""
        {
          "name": "SoldSites",
          "steps": [
            { "name": "FeatureProfiles", "FeatureProfiles": { "sold-site": { "Id": "sold-site", "Name": "Sold site", "FeatureRules": [ { "Rule": "Exclude", "Expression": "OrchardCore.Tenants*" } ] } } },
            { "name": "Settings", "SubscriptionOnboardingSettings": { "AllowPrefixOnStoreHost": true } },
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
                  "SubscriptionPart": { "BillingDuration": 1, "DurationType": "Month" },
                  "TenantOnboardingPart": { "RecipeName": "{{OrchardTestHost.BlankRecipe}}", "FeatureProfile": "sold-site" }
                }
              ]
            }
          ]
        }
        """).AsObject());

    /// <summary>
    /// Runs the task that builds the sites that were paid for, once.
    /// </summary>
    /// <param name="host">The host.</param>
    public static Task RunProvisioningAsync(OrchardTestHost host)
        => host.InTenantAsync(ShellSettings.DefaultShellName, services => services.GetServices<IBackgroundTask>().Single(task => task.GetType().Name == "TenantProvisioningBackgroundTask")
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
