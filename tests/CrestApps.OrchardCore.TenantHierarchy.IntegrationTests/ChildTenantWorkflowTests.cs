using System.Net;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Recipes;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.TenantHierarchy.Workflows;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Environment.Shell;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.TenantHierarchy.IntegrationTests;

/// <summary>
/// Runs the child tenant workflow tasks in a real parent tenant, and shows the record a child tenant belongs to on the
/// list, the edit screen and the record's own page. The tests use a parent of their own, so the shared parents keep
/// their children.
/// </summary>
[Collection(TenantHierarchyCollection.Name)]
public sealed class ChildTenantWorkflowTests : IAsyncLifetime
{
    private const string Parent = "wfparent";
    private const string Admin = "manager";
    private const string Viewer = "viewer";
    private const string OutputName = "ChildTenant";

    private static readonly string _parentAddress = $"http://{Parent}.localhost";
    private static readonly SemaphoreSlim _parentLock = new(1, 1);
    private static bool _parentReady;

    private readonly TenantHierarchyFixture _fixture;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantWorkflowTests"/> class.
    /// </summary>
    /// <param name="fixture">The shared hierarchy.</param>
    public ChildTenantWorkflowTests(TenantHierarchyFixture fixture)
    {
        _fixture = fixture;
    }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        await _parentLock.WaitAsync(TestContext.Current.CancellationToken);

        try
        {
            if (!_parentReady)
            {
                await CreateParentAsync();
                _parentReady = true;
            }
        }
        finally
        {
            _parentLock.Release();
        }
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;

    [Fact]
    public async Task CreateTask_CreatesARunningChild_RecordedForTheWorkflow()
    {
        // Arrange
        var owner = NewOwner();
        var slug = NewSlug("made");

        // Act
        var output = await RunCreateAsync(owner, slug);

        // Assert
        var entry = await FindBySlugAsync(slug);

        Assert.Null(output["Error"]);
        Assert.True((bool)output["Created"]);
        Assert.Equal(entry.EntryId, output["EntryId"]);
        Assert.Equal($"http://{slug}.{Parent}.localhost", ((string)output["Address"]).TrimEnd('/'));
        Assert.Equal(ChildTenantStatus.Ready, entry.Status);
        Assert.Equal(owner, entry.Owner);
        Assert.True(_fixture.Host.GetSettings(entry.TenantName).IsRunning());

        // The events name the workflow, and neither they nor the output carry a secret of the new tenant.
        var events = await AuditTrailHelper.GetEventsAsync(_fixture.Host, Parent, entry.EntryId);
        var names = events.Select(item => item.Event.Name).ToList();

        Assert.Contains(HierarchyAuditEventNames.Created, names);
        Assert.Contains(HierarchyAuditEventNames.SetupSucceeded, names);
        Assert.All(events, item => Assert.Equal("Workflow: Onboarding", item.Data?.UserName));
        Assert.DoesNotContain(output.Keys, key => key.Contains("Password", StringComparison.OrdinalIgnoreCase) || key.Contains("Connection", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task CreateTask_InTwoWorkflowsAtOnce_CreatesOneChild()
    {
        // Arrange
        var owner = NewOwner();
        var slug = NewSlug("once");

        // Act
        var outputs = await Task.WhenAll(RunCreateAsync(owner, slug), RunCreateAsync(owner, slug));

        // Assert
        Assert.All(outputs, output => Assert.Null(output["Error"]));
        Assert.Single(outputs, output => (bool)output["Created"]);
        Assert.Equal(outputs[0]["EntryId"], outputs[1]["EntryId"]);
        Assert.Single(await ListByOwnerAsync(owner));
    }

    [Fact]
    public async Task CreateTask_ContinuesFromASetupThatFailed()
    {
        // Arrange: what a setup that failed leaves behind, which the list shows with its reason.
        var owner = NewOwner();
        var slug = NewSlug("again");
        var failed = await _fixture.Host.InTenantAsync(Parent, async services =>
        {
            var (result, created) = await services.GetRequiredService<ChildTenantManager>().CreateAsync(new CreateChildTenantRequest
            {
                DisplayName = "Again",
                Slug = slug,
                RecipeName = "Blank",
                Owner = owner,
            });
            Assert.True(result.Succeeded, result.Error);

            var store = services.GetRequiredService<ChildTenantEntryStore>();
            var stored = await store.FindByEntryIdAsync(created.EntryId);
            stored.Status = ChildTenantStatus.Failed;
            stored.Error = "The setup failed.";
            await store.SaveAsync(stored);

            return stored;
        });

        // Act
        var output = await RunCreateAsync(owner, slug);

        // Assert
        var entry = Assert.Single(await ListByOwnerAsync(owner));

        Assert.Null(output["Error"]);
        Assert.Equal(ChildTenantStatus.Ready, entry.Status);
        Assert.NotEqual(failed.EntryId, entry.EntryId);
        Assert.Null(_fixture.Host.GetSettings(failed.TenantName));
    }

    [Fact]
    public async Task CreateTask_FollowsThePolicyOfTheParent()
    {
        // Arrange
        var owner = NewOwner();

        // Act
        var reserved = await RunCreateAsync(owner, "admin");
        Dictionary<string, object> overLimit;
        Dictionary<string, object> recipe;

        try
        {
            await UpdatePolicyAsync(policy => policy.MaxChildren = 0);
            overLimit = await RunCreateAsync(owner, NewSlug("full"));
            await UpdatePolicyAsync(policy =>
            {
                policy.MaxChildren = ParentTenantPolicy.DefaultMaxChildren;
                policy.Recipes = ["Another"];
            });
            recipe = await RunCreateAsync(owner, NewSlug("recipe"));
        }
        finally
        {
            await UpdatePolicyAsync(policy =>
            {
                policy.MaxChildren = ParentTenantPolicy.DefaultMaxChildren;
                policy.Recipes = [];
            });
        }

        // Assert
        Assert.All(new[] { reserved, overLimit, recipe }, output => Assert.NotNull(output["Error"]));
        Assert.Contains("limit of 0", (string)overLimit["Error"], StringComparison.Ordinal);
        Assert.Empty(await ListByOwnerAsync(owner));
    }

    [Fact]
    public async Task SuspendAndResumeTasks_ByOwner_StopAndStartTheChild_AndCanBeRepeated()
    {
        // Arrange
        var owner = NewOwner();
        var slug = NewSlug("paused");
        await RunCreateAsync(owner, slug);
        var entry = await FindBySlugAsync(slug);

        // Act
        var suspended = await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["Owner"] = "{{ Workflow.Input.Owner }}" }, owner);
        var stateWhileSuspended = _fixture.Host.GetSettings(entry.TenantName).IsRunning();
        var again = await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["TenantName"] = slug }, owner);
        var resumed = await RunAsync(nameof(ResumeChildTenantTask), new JsonObject { ["TenantName"] = entry.TenantName, ["Owner"] = owner.ToString() }, owner);

        // Assert
        Assert.All(new[] { suspended, again, resumed }, output => Assert.Null(output["Error"]));
        Assert.True((bool)suspended["Changed"]);
        Assert.False(stateWhileSuspended);
        Assert.False((bool)again["Changed"]);
        Assert.True((bool)resumed["Changed"]);
        Assert.True(_fixture.Host.GetSettings(entry.TenantName).IsRunning());
    }

    [Fact]
    public async Task SuspendTask_ForAnOwnerWithTwoChildren_ChangesNoneUntilItIsToldTo()
    {
        // Arrange
        var owner = NewOwner();
        await RunCreateAsync(owner, NewSlug("twoa"));
        await RunCreateAsync(owner, NewSlug("twob"));

        // Act
        var refused = await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["Owner"] = owner.ToString() });
        var runningAfterRefusal = await CountRunningAsync(owner);
        var all = await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["Owner"] = owner.ToString(), ["AllOfOwner"] = true });

        // Assert
        Assert.NotNull(refused["Error"]);
        Assert.Equal(2, runningAfterRefusal);
        Assert.Null(all["Error"]);
        Assert.Equal(0, await CountRunningAsync(owner));
    }

    [Fact]
    public async Task SuspendTask_CannotReachAChildOfAnotherParent()
    {
        // Act
        var byName = await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["TenantName"] = _fixture.BusinessFour.TenantName });
        var byEntry = await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["TenantName"] = _fixture.BusinessFour.EntryId });

        // Assert
        Assert.NotNull(byName["Error"]);
        Assert.NotNull(byEntry["Error"]);
        Assert.True(_fixture.Host.GetSettings(_fixture.BusinessFour.TenantName).IsRunning());
    }

    [Fact]
    public async Task Owner_IsNamedToThoseWhoMaySeeIt_OnTheListAndOnItsOwnPage()
    {
        // Arrange
        var title = $"Contoso {Guid.NewGuid():N}";
        var owner = await CreateClientAsync(title);
        var slug = NewSlug("shown");
        await RunCreateAsync(owner, slug);
        using var admin = await SignInAsync(Admin);
        using var viewer = await SignInAsync(Viewer);

        // Act
        var adminList = await GetHtmlAsync(admin, $"{_parentAddress}/Admin/children?Options.Search={slug}");
        var viewerList = await GetHtmlAsync(viewer, $"{_parentAddress}/Admin/children?Options.Search={slug}");
        var ownerPage = await GetHtmlAsync(admin, $"{_parentAddress}/Admin/Contents/ContentItems/{owner.Id}/Display");

        // Assert: the viewer sees that there is an owner, not which one.
        Assert.Contains(title, adminList, StringComparison.Ordinal);
        Assert.DoesNotContain(title, viewerList, StringComparison.Ordinal);
        Assert.DoesNotContain(owner.Id, viewerList, StringComparison.Ordinal);
        Assert.Contains("Owner not available", viewerList, StringComparison.Ordinal);
        Assert.Contains("data-th-owner-children", ownerPage, StringComparison.Ordinal);
        Assert.Contains($"{slug}.{Parent}.localhost", ownerPage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditScreen_SetsAndClearsTheOwner_AndLeavesItWhenNothingIsChosen()
    {
        // Arrange
        var owner = await CreateClientAsync("Fabrikam");
        var entry = await _fixture.CreateChildAsync(Parent, "Linked Later", NewSlug("later"));
        using var browser = await SignInAsync(Admin);

        // Act
        var linked = await PostEditAsync(browser, entry, new() { ["OwnerKind"] = owner.Kind, [$"OwnerValues[{owner.Kind}]"] = owner.ToString() });
        var afterLink = (await FindBySlugAsync(entry.Slug)).Owner;
        var untouched = await PostEditAsync(browser, entry, []);
        var afterUntouched = (await FindBySlugAsync(entry.Slug)).Owner;
        var unknown = await PostEditAsync(browser, entry, new() { ["OwnerKind"] = owner.Kind, [$"OwnerValues[{owner.Kind}]"] = $"{owner.Kind}:doesnotexist" });
        var afterUnknown = (await FindBySlugAsync(entry.Slug)).Owner;
        var cleared = await PostEditAsync(browser, entry, new() { ["OwnerKind"] = ChildTenantOwnerService.NoOwner });
        var afterClear = (await FindBySlugAsync(entry.Slug)).Owner;

        // Assert: a refused choice shows the screen again.
        Assert.Equal(HttpStatusCode.Redirect, linked);
        Assert.Equal(owner, afterLink);
        Assert.Equal(HttpStatusCode.Redirect, untouched);
        Assert.Equal(owner, afterUntouched);
        Assert.Equal(HttpStatusCode.OK, unknown);
        Assert.Equal(owner, afterUnknown);
        Assert.Equal(HttpStatusCode.Redirect, cleared);
        Assert.True(afterClear.IsEmpty);
    }

    [Fact]
    public async Task ChildOwnersRecipeStep_LinksAnExistingChild()
    {
        // Arrange
        var owner = NewOwner();
        var entry = await _fixture.CreateChildAsync(Parent, "From A Recipe", NewSlug("recipe"));

        // Act
        await _fixture.Host.InTenantAsync(Parent, services => OrchardTestHost.RunRecipeAsync(services, new JsonObject
        {
            ["name"] = "ChildOwnersTest",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = TenantHierarchyConstants.Recipes.ChildOwners,
                [ChildOwnersStep.EntriesName] = new JsonArray(new JsonObject
                {
                    ["ChildSlug"] = entry.Slug,
                    ["Owner"] = owner.ToString(),
                }),
            }),
        }));

        // Assert
        Assert.Equal(entry.EntryId, Assert.Single(await ListByOwnerAsync(owner)).EntryId);
    }

    private Task<Dictionary<string, object>> RunCreateAsync(RecordRef owner, string slug)
        => RunAsync(nameof(CreateChildTenantTask), new JsonObject
        {
            ["DisplayName"] = "Client {{ Workflow.Input.Slug }}",
            ["Slug"] = "{{ Workflow.Input.Slug }}",
            ["RecipeName"] = "Blank",
            ["Owner"] = "{{ Workflow.Input.Owner }}",
        }, owner, slug);

    // Runs a workflow of one task and returns what the task wrote to the output.
    private Task<Dictionary<string, object>> RunAsync(string taskName, JsonObject properties, RecordRef owner = default, string slug = null)
        => _fixture.Host.InTenantAsync(Parent, async services =>
        {
            var workflowType = new WorkflowType
            {
                WorkflowTypeId = IdGenerator.GenerateId(),
                Name = "Onboarding",
                IsEnabled = true,
                Activities =
                [
                    new ActivityRecord { ActivityId = IdGenerator.GenerateId(), Name = taskName, IsStart = true, Properties = properties },
                ],
            };
            await services.GetRequiredService<IWorkflowTypeStore>().SaveAsync(workflowType);

            var context = await services.GetRequiredService<IWorkflowManager>().StartWorkflowAsync(
                workflowType,
                input: new Dictionary<string, object> { ["Owner"] = owner.ToString(), ["Slug"] = slug });

            return Assert.IsType<Dictionary<string, object>>(context.Output[OutputName]);
        });

    private Task<RecordRef> CreateClientAsync(string title)
        => _fixture.Host.InTenantAsync(Parent, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var item = await contentManager.NewAsync("Client");
            item.DisplayText = title;
            await contentManager.CreateAsync(item, VersionOptions.Published);

            return new RecordRef(RecordKinds.ContentItem, item.ContentItemId);
        });

    private Task<IReadOnlyList<ChildTenantEntry>> ListByOwnerAsync(RecordRef owner)
        => _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantEntryStore>().ListByOwnerAsync(owner));

    private Task<ChildTenantEntry> FindBySlugAsync(string slug)
        => _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantEntryStore>().FindBySlugAsync(slug));

    private Task UpdatePolicyAsync(Action<ParentTenantPolicy> change)
        => _fixture.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var settings = _fixture.Host.GetSettings(Parent);
            var policy = settings.GetParentPolicy();
            change(policy);
            var (result, _) = await services.GetRequiredService<TenantHierarchyPlatformService>().UpdateParentAsync(Parent, settings.GetHierarchyDisplayName(), policy);
            Assert.True(result.Succeeded, result.Error);
        });

    private async Task<int> CountRunningAsync(RecordRef owner)
        => (await ListByOwnerAsync(owner)).Count(entry => _fixture.Host.GetSettings(entry.TenantName).IsRunning());

    private async Task<TestBrowser> SignInAsync(string userName)
    {
        var browser = _fixture.Host.CreateBrowser();
        await browser.SignInAsync(_parentAddress, userName, _fixture.Password);

        return browser;
    }

    private static async Task<string> GetHtmlAsync(TestBrowser browser, string url)
    {
        var response = await browser.NavigateAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private static async Task<HttpStatusCode> PostEditAsync(TestBrowser browser, ChildTenantEntry entry, Dictionary<string, string> fields)
    {
        var url = $"{_parentAddress}/Admin/children/{entry.EntryId}/edit";
        fields["__RequestVerificationToken"] = await browser.GetAntiforgeryTokenAsync(url);
        fields["DisplayName"] = entry.DisplayName;
        fields["Slug"] = entry.Slug;

        return (await browser.PostAsync(url, fields)).StatusCode;
    }

    private async Task CreateParentAsync()
    {
        await _fixture.Host.CreateTenantAsync(Parent, $"{Parent}.localhost");
        await _fixture.Host.SetupTenantAsync(Parent, "Blank", Admin, _fixture.Password);
        await _fixture.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var (made, errors) = await services.GetRequiredService<TenantHierarchyPlatformService>().MakeParentAsync(Parent, Parent, "Workflow Parent", new ParentTenantPolicy());
            Assert.True(made.Succeeded, $"{made.Error} {string.Join(' ', errors.Values)}");
        });
        await _fixture.Host.InTenantAsync(Parent, async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();
            string[] wanted = ["OrchardCore.Workflows", "OrchardCore.Contents", "OrchardCore.ContentTypes", "OrchardCore.Recipes"];
            await features.EnableFeaturesAsync((await features.GetAvailableFeaturesAsync()).Where(feature => wanted.Contains(feature.Id)), force: true);
        });
        await _fixture.Host.InTenantAsync(Parent, async services =>
        {
            await services.GetRequiredService<IContentDefinitionManager>().AlterTypeDefinitionAsync("Client", type => type
                .DisplayedAs("Client")
                .Creatable()
                .Listable());

            // A user whose only permissions are to reach the admin and view the child tenants.
            var role = new Role { RoleName = "Child Tenant Viewer" };
            role.RoleClaims.Add(new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = "AccessAdminPanel" });
            role.RoleClaims.Add(new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = TenantHierarchyPermissions.ViewChildTenants.Name });
            Assert.True((await services.GetRequiredService<RoleManager<IRole>>().CreateAsync(role)).Succeeded);
        });
        await _fixture.Host.InTenantAsync(Parent, async services =>
        {
            var userManager = services.GetRequiredService<UserManager<IUser>>();
            var user = new User { UserName = Viewer, Email = $"{Viewer}@example.invalid", EmailConfirmed = true, IsEnabled = true };
            Assert.True((await userManager.CreateAsync(user, _fixture.Password)).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(user, "Child Tenant Viewer")).Succeeded);
        });
    }

    private static RecordRef NewOwner()
        => new("Contract", Guid.NewGuid().ToString("N"));

    private static string NewSlug(string prefix)
        => string.Concat(prefix, Guid.NewGuid().ToString("N").AsSpan(0, 8));
}
