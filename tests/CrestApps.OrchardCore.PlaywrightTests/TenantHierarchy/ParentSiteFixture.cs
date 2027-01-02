using System.Text.Json.Nodes;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.SiteBackups;
using CrestApps.OrchardCore.TenantHierarchy;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Theming;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Environment.Shell;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.PlaywrightTests.TenantHierarchy;

/// <summary>
/// A parent tenant with clients (content items) and the workflows that look after their sites. The tenant hierarchy
/// needs its guards in the host, so it runs on a host of its own.
/// </summary>
public sealed class ParentSiteFixture : IAsyncLifetime
{
    private const string Parent = "agency";
    private const string ClientType = "Client";

    private readonly SiteFixture _site;
    private readonly string _backups = Directory.CreateTempSubdirectory("crestapps-playwright-backups-").FullName;

    /// <summary>
    /// Initializes a new instance of the <see cref="ParentSiteFixture"/> class.
    /// </summary>
    /// <param name="site">The shared fixture, for its browser.</param>
    public ParentSiteFixture(SiteFixture site)
    {
        _site = site;
    }

    /// <summary>
    /// Gets the host.
    /// </summary>
    public OrchardTestHost Host { get; private set; }

    /// <summary>
    /// Gets the address of the parent tenant.
    /// </summary>
    public Uri Address { get; private set; }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        if (_site.SkipReason is not null)
        {
            return;
        }

        var options = new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(ParentSiteFixture).Assembly,
            Name = "playwright-th",
            RunBackgroundTasks = false,
            SiteTimeZone = "America/Los_Angeles",
            ConfigureOrchard = orchardCore => orchardCore.AddTenantHierarchy(),
        };
        options.Configuration["TenantHierarchy:Scheme"] = "http";
        options.Configuration["TenantHierarchy:PlatformDomain"] = "localhost";

        options.Configuration["OrchardCore:CrestApps:SiteBackups:Folder"] = Path.Combine(_backups, "store");
        options.Configuration["OrchardCore:CrestApps:SiteBackups:WorkFolder"] = Path.Combine(_backups, "work");
        options.Configuration["OrchardCore:CrestApps:SiteBackups:EncryptionKey"] = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

        Host = await OrchardTestHost.StartAsync(options);
        await Host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, TenantHierarchyConstants.Features.Platform);
        await Host.AddTenantAsync(Parent, null, $"{Parent}.localhost");
        Address = (await Host.SetupTenantAsync(Parent, OrchardTestHost.BlankRecipe)).BaseAddress;

        await Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, "OrchardCore.Tenants.FeatureProfiles", "OrchardCore.Recipes.Core");
        await Host.RunRecipeAsync(ShellSettings.DefaultShellName, Recipe(new JsonObject
        {
            ["name"] = "FeatureProfiles",
            ["FeatureProfiles"] = new JsonObject
            {
                ["starter"] = new JsonObject
                {
                    ["Id"] = "starter",
                    ["Name"] = "Starter features",
                    ["FeatureRules"] = new JsonArray(new JsonObject { ["Rule"] = "Exclude", ["Expression"] = "OrchardCore.Forms" }),
                },
            },
        }));
        await Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var (made, errors) = await services.GetRequiredService<TenantHierarchyPlatformService>().MakeParentAsync(Parent, Parent, "Agency", new ParentTenantPolicy { FeatureProfiles = ["starter"] });
            Assert.True(made.Succeeded, $"{made.Error} {string.Join(' ', errors.Values)}");
        });
        await Host.EnableFeaturesAsync(
            Parent,
            "OrchardCore.Contents",
            "OrchardCore.ContentTypes",
            "OrchardCore.Workflows",
            OrchardCoreFeatureIds.EmailSmtp,
            "OrchardCore.Recipes.Core",
            "CrestApps.OrchardCore.Transactions",
            SiteBackupsConstants.Feature);

        // The mail goes into a folder, so nothing leaves the test.
        await Host.RunRecipeAsync(Parent, Recipe(new JsonObject
        {
            ["name"] = "Settings",
            ["EmailSettings"] = new JsonObject { ["DefaultProviderName"] = "SMTP" },
            ["SmtpSettings"] = new JsonObject
            {
                ["IsEnabled"] = true,
                ["DefaultSender"] = "agency@example.com",
                ["DeliveryMethod"] = "SpecifiedPickupDirectory",
                ["PickupDirectoryLocation"] = "outbox",
            },
        }));
        await Host.InTenantAsync(Parent, services => services.GetRequiredService<IContentDefinitionManager>().AlterTypeDefinitionAsync(ClientType, type => type
            .WithDisplayName("Client")
            .Creatable()
            .Listable()));

        // The transaction of an unpaid invoice names the record it is for, which is also the owner of the site.
        const string owner = "Content:{{ Workflow.Input.ReferenceId }}";
        await SaveWorkflowAsync("Suspend unpaid clients", "TransactionOverdueEvent", "SuspendChildTenantTask", owner);
        await SaveWorkflowAsync("Resume paid clients", "TransactionSettledEvent", "ResumeChildTenantTask", owner);
    }

    /// <summary>
    /// Opens a page of the parent tenant, signed in as its administrator. Skips the calling test when there is no
    /// browser.
    /// </summary>
    /// <param name="viewportName">The name of the viewport.</param>
    public async Task<SitePage> OpenAsync(string viewportName)
    {
        // The address is not set when the tests are skipped, and the shared fixture skips before it is read.
        var page = await _site.OpenAsync(Address ?? _site.SiteUrl, Viewport.Named(viewportName));
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        return page;
    }

    /// <summary>
    /// Opens a page of the platform, the Default tenant, signed in as its administrator. Skips the calling test when
    /// there is no browser.
    /// </summary>
    /// <param name="viewportName">The name of the viewport.</param>
    public async Task<SitePage> OpenPlatformAsync(string viewportName)
    {
        var page = await _site.OpenAsync(Host?.BaseAddress ?? _site.SiteUrl, Viewport.Named(viewportName));
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        return page;
    }

    /// <summary>
    /// Adds a client, without a site.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The record.</returns>
    public Task<RecordRef> AddClientAsync(string name)
        => Host.InTenantAsync(Parent, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var client = await contentManager.NewAsync(ClientType);
            client.DisplayText = name;
            await contentManager.CreateAsync(client, VersionOptions.Published);

            return new RecordRef(RecordKinds.ContentItem, client.ContentItemId);
        });

    /// <summary>
    /// Creates the site of a client the way a workflow does.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="slug">The address.</param>
    /// <param name="owner">The client, or an empty reference.</param>
    /// <returns>The registry entry of the site.</returns>
    public Task<ChildTenantEntry> AddSiteAsync(string name, string slug, RecordRef owner = default)
        => Host.InTenantAsync(Parent, async services =>
        {
            var created = await services.GetRequiredService<IChildTenantProvisioner>().EnsureCreatedAsync(
                new CreateChildTenantRequest
                {
                    DisplayName = name,
                    Slug = slug,
                    RecipeName = OrchardTestHost.BlankRecipe,
                    Owner = owner,
                    CreationKey = slug,
                },
                new HierarchyActor(null, "Workflow: Onboarding"), cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(created.Result.Succeeded, created.Result.Error);

            return created.Entry;
        });

    /// <summary>
    /// Gives a site a plan with limits.
    /// </summary>
    /// <param name="entryId">The registry entry of the site.</param>
    /// <param name="name">The name of the plan.</param>
    /// <param name="limits">The limits, by kind.</param>
    public Task LimitAsync(string entryId, string name, Dictionary<string, long> limits)
        => Host.InTenantAsync(Parent, async services =>
        {
            var (result, _, _, _) = await services.GetRequiredService<ChildTenantManager>().SetPlanAsync(entryId, new ChildTenantPlan { Name = name, Limits = limits });
            Assert.True(result.Succeeded, result.Error);
        });

    /// <summary>
    /// Raises a transaction event, as the Transactions module does when an invoice of the client becomes overdue or is
    /// paid.
    /// </summary>
    /// <param name="eventName">The event.</param>
    /// <param name="client">The client.</param>
    public Task RaiseAsync(string eventName, RecordRef client)
        => Host.InTenantAsync(Parent, services => services.GetRequiredService<IWorkflowManager>().TriggerEventAsync(
            eventName,
            new Dictionary<string, object>
            {
                ["TransactionId"] = $"invoice-{client.Id}",
                ["ReferenceType"] = ClientType,
                ["ReferenceId"] = client.Id,
            },
            $"invoice-{client.Id}"));

    /// <summary>
    /// Adds a workflow with one activity of its own, which nothing starts.
    /// </summary>
    /// <param name="activityName">The activity.</param>
    /// <returns>The document id of the workflow type and the id of the activity.</returns>
    public Task<(long WorkflowTypeId, string ActivityId)> AddDraftAsync(string activityName)
        => Host.InTenantAsync(Parent, async services =>
        {
            var activity = new ActivityRecord { ActivityId = IdGenerator.GenerateId(), Name = activityName, X = 40, Y = 40, IsStart = true };
            var workflowType = new WorkflowType
            {
                WorkflowTypeId = IdGenerator.GenerateId(),
                Name = $"Editing {activityName}",
                Activities = [activity],
            };
            await services.GetRequiredService<IWorkflowTypeStore>().SaveAsync(workflowType);

            return (workflowType.Id, activity.ActivityId);
        });

    /// <summary>
    /// Opens a page of a child tenant, for somebody who is not signed in. Skips the calling test when there is no browser.
    /// </summary>
    /// <param name="url">The absolute address, as an e-mail names it, without the port of the test host.</param>
    /// <param name="viewportName">The name of the viewport.</param>
    public async Task<SitePage> OpenChildAsync(string url, string viewportName)
    {
        var address = new UriBuilder(url) { Port = Host.BaseAddress.Port }.Uri;
        var page = await _site.OpenAsync(new Uri(address.GetLeftPart(UriPartial.Authority) + "/"), Viewport.Named(viewportName));
        await page.GotoAsync(address.PathAndQuery.TrimStart('/'));

        return page;
    }

    /// <summary>
    /// Shows a child tenant in the CrestApps theme.
    /// </summary>
    /// <param name="child">The registry entry of the child.</param>
    public async Task UseThemeAsync(ChildTenantEntry child)
    {
        await Host.EnableFeaturesAsync(child.TenantName, "OrchardCore.Recipes.Core", ThemingConstants.CrestAppsThemeId);
        await Host.RunRecipeAsync(child.TenantName, Recipe(
            new JsonObject { ["name"] = "Themes", ["Site"] = ThemingConstants.CrestAppsThemeId },
            new JsonObject { ["name"] = "Settings", ["SiteName"] = child.DisplayName }));
    }

    /// <summary>
    /// Returns the text of the e-mails the parent sent to an address, in no particular order.
    /// </summary>
    /// <param name="email">The address.</param>
    public IReadOnlyList<string> GetEmails(string email)
    {
        var outbox = Path.Combine(Host.ContentRootPath, "Sites", Parent, "Emails", "outbox");

        return !Directory.Exists(outbox)
            ? []
            : [.. Directory.EnumerateFiles(outbox, "*.eml")
                .Select(file => MimeMessage.Load(file, TestContext.Current.CancellationToken))
                .Where(message => message.To.Mailboxes.Any(mailbox => mailbox.Address == email))
                .Select(message => message.TextBody)];
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Host is not null)
        {
            await Host.DisposeAsync();
        }

        Directory.Delete(_backups, recursive: true);
    }

    private static JsonObject Recipe(params JsonNode[] steps)
        => new() { ["name"] = "ParentSite", ["steps"] = new JsonArray(steps) };

    private Task SaveWorkflowAsync(string name, string eventName, string taskName, string owner)
        => Host.InTenantAsync(Parent, services => services.GetRequiredService<IWorkflowTypeStore>().SaveAsync(new WorkflowType
        {
            WorkflowTypeId = IdGenerator.GenerateId(),
            Name = name,
            IsEnabled = true,
            Activities =
            [
                new ActivityRecord { ActivityId = "started", Name = eventName, IsStart = true, X = 40, Y = 40 },
                new ActivityRecord { ActivityId = "change", Name = taskName, X = 40, Y = 240, Properties = new() { ["Owner"] = owner } },
            ],
            Transitions = [new Transition { Id = 1, SourceActivityId = "started", SourceOutcomeName = "Done", DestinationActivityId = "change" }],
        }));
}
