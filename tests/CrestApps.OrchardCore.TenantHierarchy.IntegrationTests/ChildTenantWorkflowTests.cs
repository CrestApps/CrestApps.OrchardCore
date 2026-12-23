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
using OrchardCore.Locking.Distributed;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;
using YesSql;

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
    public async Task CreateTask_StoppedBeforeTheEntryKnewItsTenant_ContinuesWithThatTenant()
    {
        // Arrange: the application stopped after the tenant was written and before the entry was told which one it is.
        var owner = NewOwner();
        var slug = NewSlug("linked");
        var interrupted = await CreateWithoutSetupAsync(owner, slug);
        await UpdateEntryAsync(interrupted.EntryId, entry => entry.TenantId = null);

        // Act
        var output = await RunCreateAsync(owner, slug);

        // Assert
        var entry = Assert.Single(await ListByOwnerAsync(owner));

        Assert.Null(output["Error"]);
        Assert.False((bool)output["Created"]);
        Assert.Equal(interrupted.EntryId, entry.EntryId);
        Assert.Equal(interrupted.TenantId, entry.TenantId);
        Assert.Equal(ChildTenantStatus.Ready, entry.Status);
        Assert.True(_fixture.Host.GetSettings(interrupted.TenantName).IsRunning());
    }

    [Fact]
    public async Task CreateTask_StoppedBeforeTheTenantWasWritten_CleansUpAndCreatesIt()
    {
        // Arrange: the application stopped after the entry was saved and before the tenant was written.
        var owner = NewOwner();
        var slug = NewSlug("missing");
        var entryId = IdGenerator.GenerateId();
        await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantEntryStore>().SaveAsync(new ChildTenantEntry
        {
            EntryId = entryId,
            TenantName = $"cmissing{Guid.NewGuid():N}".Substring(0, 24),
            Slug = slug,
            DisplayName = "Missing",
            Host = $"{slug}.{Parent}.localhost",
            RecipeName = "Blank",
            Owner = owner,
            Status = ChildTenantStatus.Provisioning,
            CreatedUtc = DateTime.UtcNow,
        }));

        // Act
        var output = await RunCreateAsync(owner, slug);

        // Assert
        var entry = Assert.Single(await ListByOwnerAsync(owner));

        Assert.Null(output["Error"]);
        Assert.True((bool)output["Created"]);
        Assert.NotEqual(entryId, entry.EntryId);
        Assert.Equal(ChildTenantStatus.Ready, entry.Status);
        Assert.True(_fixture.Host.GetSettings(entry.TenantName).IsRunning());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASetupStoppedAfterTheTenantStarted_IsFinished_AndItsSetupAccountIsTurnedOff(bool byMaintenance)
    {
        // Arrange: the tenant runs, the setup account can sign in, and the entry still says that it is being set up.
        var owner = NewOwner();
        var slug = NewSlug("halfway");
        await RunCreateAsync(owner, slug);
        var ready = await FindBySlugAsync(slug);
        var accountId = ready.BootstrapUserId;
        await SetBootstrapUserEnabledAsync(ready.TenantName, accountId);
        await UpdateEntryAsync(ready.EntryId, entry =>
        {
            entry.Status = ChildTenantStatus.Provisioning;
            entry.BootstrapUserId = null;
            entry.CreatedUtc = DateTime.UtcNow.AddHours(-1);
        });

        // Act
        string error = null;

        if (byMaintenance)
        {
            await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantManager>().ContinueInterruptedAsync());
        }
        else
        {
            error = (string)(await RunCreateAsync(owner, slug))["Error"];
        }

        // Assert
        var entry = Assert.Single(await ListByOwnerAsync(owner));

        Assert.Null(error);
        Assert.Equal(ready.EntryId, entry.EntryId);
        Assert.Equal(ChildTenantStatus.Ready, entry.Status);
        Assert.Equal(accountId, entry.BootstrapUserId);
        Assert.False(await IsUserEnabledAsync(entry.TenantName, accountId));
    }

    [Fact]
    public async Task AnOwnerSavedDuringASetup_IsKept()
    {
        // Arrange
        var owner = NewOwner();
        var other = NewOwner();
        var created = await CreateWithoutSetupAsync(owner, NewSlug("during"));

        // Act: the owner is saved as soon as the setup is seen running.
        var setup = _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ITenantHierarchyBroker>().SetupChildAsync(created.EntryId));

        while (!setup.IsCompleted && _fixture.Host.GetSettings(created.TenantName).IsUninitialized())
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        await UpdateEntryAsync(created.EntryId, entry => entry.Owner = other);
        var result = await setup;

        // Assert
        var entry = Assert.Single(await ListByOwnerAsync(other));

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(ChildTenantStatus.Ready, entry.Status);
        Assert.Empty(await ListByOwnerAsync(owner));
    }

    [Fact]
    public async Task AChildAnotherRunIsChanging_IsLeftAlone_AndTheTaskSaysBusy()
    {
        // Arrange
        var owner = NewOwner();
        var slug = NewSlug("locked");
        await RunCreateAsync(owner, slug);
        var entry = await FindBySlugAsync(slug);

        // Act: another run holds the child tenant while a person tries every change.
        var results = await _fixture.Host.InTenantAsync(Parent, async services =>
        {
            var (locker, locked) = await services.GetRequiredService<IDistributedLock>().TryAcquireLockAsync(
                $"TenantHierarchy:Child:{entry.EntryId}",
                TimeSpan.FromSeconds(5),
                TimeSpan.FromMinutes(5));
            Assert.True(locked);

            await using (locker)
            {
                var manager = services.GetRequiredService<ChildTenantManager>();

                return new[] { await manager.SuspendAsync(entry.EntryId), await manager.RemoveAsync(entry.EntryId) };
            }
        });
        var afterwards = await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["TenantName"] = slug });

        // Assert
        Assert.All(results, result => Assert.True(result.IsBusy, result.Error));
        Assert.Null(afterwards["Error"]);
        Assert.True((bool)afterwards["Changed"]);
    }

    [Fact]
    public async Task ARemovalThatWasStopped_CannotBeResumed_AndIsCarriedOut()
    {
        // Arrange: the application stopped while it removed the child tenant.
        var owner = NewOwner();
        var slug = NewSlug("removing");
        await RunCreateAsync(owner, slug);
        await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["TenantName"] = slug });
        var entry = await FindBySlugAsync(slug);
        await UpdateEntryAsync(entry.EntryId, stored => stored.Status = ChildTenantStatus.Removing);

        // Act
        var byWorkflow = await RunAsync(nameof(ResumeChildTenantTask), new JsonObject { ["TenantName"] = slug });
        var byPerson = await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantManager>().ResumeAsync(entry.EntryId));
        var stateAfterResume = _fixture.Host.GetSettings(entry.TenantName).IsRunning();
        await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantManager>().ContinueInterruptedAsync());

        // Assert
        Assert.NotNull(byWorkflow["Error"]);
        Assert.False(byPerson.Succeeded);
        Assert.False(stateAfterResume);
        Assert.Null(_fixture.Host.GetSettings(entry.TenantName));
        Assert.Empty(await ListByOwnerAsync(owner));
    }

    [Fact]
    public async Task ResumeTask_LeavesAChildAPersonSuspended_UntilItIsToldTo()
    {
        // Arrange
        var owner = NewOwner();
        var slug = NewSlug("person");
        await RunCreateAsync(owner, slug);
        var entry = await FindBySlugAsync(slug);
        await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantManager>().SuspendAsync(entry.EntryId, "Abuse report"));

        // Act
        var paid = await RunAsync(nameof(ResumeChildTenantTask), new JsonObject { ["Owner"] = owner.ToString() });
        var stateAfterPayment = _fixture.Host.GetSettings(entry.TenantName).IsRunning();
        var asked = await RunAsync(nameof(ResumeChildTenantTask), new JsonObject { ["Owner"] = owner.ToString(), ["IncludeSuspendedByPerson"] = true });

        // Assert
        Assert.Contains("Abuse report", (string)paid["Error"], StringComparison.Ordinal);
        Assert.False(stateAfterPayment);
        Assert.Null(asked["Error"]);
        Assert.True(_fixture.Host.GetSettings(entry.TenantName).IsRunning());
    }

    [Fact]
    public async Task AStateAnotherServerStored_DecidesAboutTheChange()
    {
        // Arrange: another server suspended the child tenant, and this one has not followed yet.
        var owner = NewOwner();
        var slug = NewSlug("stale");
        await RunCreateAsync(owner, slug);
        var entry = await FindBySlugAsync(slug);
        var stored = await _fixture.Host.ShellSettingsManager.LoadSettingsAsync(entry.TenantName);
        stored.VersionId = IdGenerator.GenerateId();
        await _fixture.Host.ShellSettingsManager.SaveSettingsAsync(stored.AsDisabled());
        var localState = _fixture.Host.GetSettings(entry.TenantName).IsRunning();

        // Act
        var output = await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["Owner"] = owner.ToString() });

        // Assert
        Assert.True(localState);
        Assert.Null(output["Error"]);
        Assert.False((bool)output["Changed"]);
        Assert.True(_fixture.Host.GetSettings(entry.TenantName).IsDisabled());
    }

    [Fact]
    public async Task KeepSuspended_OverHttp_NeedsThePermission_AndStopsTheWorkflow()
    {
        // Arrange
        var owner = NewOwner();
        var slug = NewSlug("held");
        await RunCreateAsync(owner, slug);
        await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["TenantName"] = slug, ["Reason"] = "Invoice 12 is overdue" });
        var entry = await FindBySlugAsync(slug);
        var page = $"{_parentAddress}/Admin/children/{entry.EntryId}/suspend";
        var action = $"{_parentAddress}/Admin/children/{entry.EntryId}/keep-suspended";
        using var admin = await SignInAsync(Admin);
        using var viewer = await SignInAsync(Viewer);

        // Act
        var viewerPage = await viewer.GetAsync(page);
        await viewer.PostAsync(action, new Dictionary<string, string> { ["__RequestVerificationToken"] = await viewer.GetAntiforgeryTokenAsync($"{_parentAddress}/Admin/children") });
        var afterViewer = (await FindBySlugAsync(slug)).Suspension;
        var form = await GetHtmlAsync(admin, page);
        var held = await admin.PostAsync(action, new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await admin.GetAntiforgeryTokenAsync(page),
            ["Reason"] = "Under investigation",
        });
        var paid = await RunAsync(nameof(ResumeChildTenantTask), new JsonObject { ["Owner"] = owner.ToString() });
        var list = await GetHtmlAsync(admin, $"{_parentAddress}/Admin/children?Options.Search={slug}");

        // Assert
        Assert.NotEqual(HttpStatusCode.OK, viewerPage.StatusCode);
        Assert.Null(afterViewer.HeldUtc);
        Assert.Contains("keep-suspended", form, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, held.StatusCode);
        Assert.Contains("Under investigation", (string)paid["Error"], StringComparison.Ordinal);
        Assert.False(_fixture.Host.GetSettings(entry.TenantName).IsRunning());
        Assert.Contains("Invoice 12 is overdue", list, StringComparison.Ordinal);
        Assert.Contains("Under investigation", list, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StoredSetupErrors_LoseTheirSecrets()
    {
        // Arrange: an error as it was stored before secrets were taken out.
        var owner = NewOwner();
        var created = await CreateWithoutSetupAsync(owner, NewSlug("secret"));
        await UpdateEntryAsync(created.EntryId, entry =>
        {
            entry.Status = ChildTenantStatus.Failed;
            entry.Error = "Login failed for 'Server=db;User ID=north_user;Password=hunter2'.";
        });

        // Act
        await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ITenantHierarchyBroker>().RedactErrorsAsync());

        // Assert
        var error = Assert.Single(await ListByOwnerAsync(owner)).Error;

        Assert.StartsWith("Login failed for '", error, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", error, StringComparison.Ordinal);
        Assert.DoesNotContain("north_user", error, StringComparison.Ordinal);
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

    [Theory]
    [InlineData(ChildTenantStatus.Provisioning, false)]
    [InlineData(ChildTenantStatus.Failed, true)]
    [InlineData(ChildTenantStatus.Failed, false)]
    public async Task ASiteThatExists_IsNeverRemovedWithItsSetup(ChildTenantStatus status, bool isRunning)
    {
        // Arrange: the site was set up, and the entry says that its setup was not finished or that it failed.
        var owner = NewOwner();
        var slug = NewSlug("site");
        await RunCreateAsync(owner, slug);
        var entry = await FindBySlugAsync(slug);
        var accountId = entry.BootstrapUserId;

        if (!isRunning)
        {
            await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["TenantName"] = slug, ["Reason"] = "Invoice 12 is overdue" });
        }

        await UpdateEntryAsync(entry.EntryId, stored =>
        {
            stored.Status = status;
            stored.BootstrapUserId = null;
            stored.CreatedUtc = DateTime.UtcNow.AddHours(-1);
        });

        // Act
        await ContinueInterruptedAsync();
        var afterMaintenance = await FindBySlugAsync(slug);
        var retried = await _fixture.Host.InTenantAsync(Parent, async services => (await services.GetRequiredService<ChildTenantManager>().RetryAsync(entry.EntryId)).Result);
        var discarded = await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantManager>().DiscardAsync(entry.EntryId));
        var repeated = await RunCreateAsync(owner, slug);

        // Assert
        var isInterrupted = status == ChildTenantStatus.Provisioning;
        var left = Assert.Single(await ListByOwnerAsync(owner));

        Assert.Equal(isInterrupted ? ChildTenantStatus.Ready : ChildTenantStatus.Failed, afterMaintenance.Status);
        Assert.Equal(isRunning ? null : "Invoice 12 is overdue", afterMaintenance.Suspension?.Reason);
        Assert.False(retried.Succeeded);
        Assert.False(discarded.Succeeded);
        Assert.False((bool)repeated["Created"]);
        Assert.Equal(isInterrupted, repeated["Error"] is null);
        Assert.Equal(entry.EntryId, left.EntryId);
        Assert.Equal(entry.TenantId, left.TenantId);
        Assert.Equal(isRunning, _fixture.Host.GetSettings(entry.TenantName).IsRunning());

        // The site and its database are still there, so it can be put back into use.
        if (!isInterrupted)
        {
            using var admin = await SignInAsync(Admin);
            var list = await GetHtmlAsync(admin, $"{_parentAddress}/Admin/children?Options.Search={slug}");

            Assert.Contains("Suspend and resume it to finish the setup", list, StringComparison.Ordinal);
            Assert.DoesNotContain($"/children/{entry.EntryId}/retry", list, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain($"/children/{entry.EntryId}/discard", list, StringComparison.OrdinalIgnoreCase);
        }

        var finished = await _fixture.Host.InTenantAsync(Parent, async services =>
        {
            var manager = services.GetRequiredService<ChildTenantManager>();

            if (isRunning)
            {
                var suspended = await manager.SuspendAsync(entry.EntryId);
                Assert.True(suspended.Succeeded, suspended.Error);
            }

            return await manager.ResumeAsync(entry.EntryId);
        });

        Assert.True(finished.Succeeded, finished.Error);
        Assert.Equal(ChildTenantStatus.Ready, (await FindBySlugAsync(slug)).Status);
        Assert.False(await IsUserEnabledAsync(entry.TenantName, accountId));
    }

    [Theory]
    [InlineData(ChildTenantStatus.Failed, true, false)]
    [InlineData(ChildTenantStatus.Failed, false, false)]
    [InlineData(ChildTenantStatus.Provisioning, false, false)]
    [InlineData(ChildTenantStatus.Removing, false, true)]
    [InlineData(ChildTenantStatus.Ready, true, false)]
    public async Task TheBroker_RefusesToRemoveASiteThatExists_WhoeverAsks(ChildTenantStatus status, bool isRunning, bool isDiscarded)
    {
        // Arrange
        var slug = NewSlug("kept");
        await RunCreateAsync(NewOwner(), slug);
        var entry = await FindBySlugAsync(slug);

        if (!isRunning)
        {
            await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["TenantName"] = slug });
        }

        await UpdateEntryAsync(entry.EntryId, stored =>
        {
            stored.Status = status;
            stored.IsDiscarded = isDiscarded;
        });

        // Act
        var result = await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ITenantHierarchyBroker>().RemoveChildAsync(entry.EntryId));

        // Assert
        Assert.False(result.Succeeded);
        Assert.NotNull(_fixture.Host.GetSettings(entry.TenantName));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEntryThatIsBeingRemoved_WhoseTenantThePlatformTookAway_IsDismissed_AndTheTenantStays(bool byMaintenance)
    {
        // Arrange
        var owner = NewOwner();
        var slug = NewSlug("moved");
        await RunCreateAsync(owner, slug);
        await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["TenantName"] = slug });
        var entry = await FindBySlugAsync(slug);
        await UpdateEntryAsync(entry.EntryId, stored => stored.Status = ChildTenantStatus.Removing);
        await _fixture.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var detached = await services.GetRequiredService<TenantHierarchyPlatformService>().DetachChildAsync(entry.TenantName);
            Assert.True(detached.Succeeded, detached.Error);
        });

        // Act
        if (byMaintenance)
        {
            await ContinueInterruptedAsync();
        }
        else
        {
            var dismissed = await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantManager>().DismissAsync(entry.EntryId));
            Assert.True(dismissed.Succeeded, dismissed.Error);
        }

        // Assert
        Assert.Empty(await ListByOwnerAsync(owner));
        Assert.Equal(entry.TenantId, _fixture.Host.GetSettings(entry.TenantName)?.TenantId);
    }

    [Fact]
    public async Task ARunningSiteWhoseSetupWasNotFinished_IsSuspended_AndItsAccountIsTurnedOffWhenItRuns()
    {
        // Arrange
        var slug = NewSlug("stuck");
        await RunCreateAsync(NewOwner(), slug);
        var entry = await FindBySlugAsync(slug);
        var accountId = entry.BootstrapUserId;
        await SetBootstrapUserEnabledAsync(entry.TenantName, accountId);
        await UpdateEntryAsync(entry.EntryId, stored =>
        {
            stored.Status = ChildTenantStatus.Provisioning;
            stored.BootstrapUserId = null;
        });

        // Act
        var suspended = await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["TenantName"] = slug });
        var afterSuspend = await FindBySlugAsync(slug);
        var isDisabled = _fixture.Host.GetSettings(entry.TenantName).IsDisabled();
        var resumed = await RunAsync(nameof(ResumeChildTenantTask), new JsonObject { ["TenantName"] = slug });

        // Assert
        Assert.Null(suspended["Error"]);
        Assert.True(isDisabled);
        Assert.Equal(ChildTenantStatus.Ready, afterSuspend.Status);
        Assert.True(afterSuspend.Suspension.IsByAutomation);
        Assert.Null(resumed["Error"]);
        Assert.True(_fixture.Host.GetSettings(entry.TenantName).IsRunning());
        Assert.False(await IsUserEnabledAsync(entry.TenantName, accountId));
        Assert.Equal(accountId, (await FindBySlugAsync(slug)).BootstrapUserId);
    }

    [Theory]
    [InlineData("maintenance")]
    [InlineData("change")]
    [InlineData("create")]
    public async Task ASiteThePlatformTurnsOn_WithItsSetupAccountOn_HasItTurnedOff(string by)
    {
        // Arrange: the site was suspended before its setup was finished, so its setup account can still sign in.
        var owner = NewOwner();
        var slug = NewSlug("turnedon");
        var (entry, accountId) = await CreateSuspendedWithSetupAccountAsync(owner, slug, ChildTenantStatus.Provisioning);
        await ContinueInterruptedAsync();
        await _fixture.Host.ShellHost.UpdateShellSettingsAsync(_fixture.Host.GetSettings(entry.TenantName).AsRunning());

        // Act
        switch (by)
        {
            case "maintenance":
                await ContinueInterruptedAsync();
                break;

            case "change":
                var reloaded = await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantManager>().ReloadAsync(entry.EntryId));
                Assert.True(reloaded.Succeeded, reloaded.Error);
                break;

            default:
                Assert.Null((await RunCreateAsync(owner, slug))["Error"]);
                break;
        }

        // Assert
        Assert.False(await IsUserEnabledAsync(entry.TenantName, accountId));
        Assert.Equal(ChildTenantStatus.Ready, (await FindBySlugAsync(slug)).Status);
        Assert.True(_fixture.Host.GetSettings(entry.TenantName).IsRunning());
    }

    [Fact]
    public async Task AChildMovedWhileItsParentIsOffline_HasItsSetupAccountTurnedOff()
    {
        // Arrange: nobody can read the entry of the old parent, which says that the setup was not finished.
        var slug = NewSlug("moving");
        await RunCreateAsync(NewOwner(), slug);
        var entry = await FindBySlugAsync(slug);
        await SetBootstrapUserEnabledAsync(entry.TenantName, entry.BootstrapUserId);
        await UpdateEntryAsync(entry.EntryId, stored => stored.Status = ChildTenantStatus.Provisioning);
        await _fixture.Host.ShellHost.UpdateShellSettingsAsync(_fixture.Host.GetSettings(Parent).AsDisabled());

        // Act
        TenantHierarchyResult moved;

        try
        {
            moved = await _fixture.Host.InTenantAsync(ShellSettings.DefaultShellName, services =>
                services.GetRequiredService<TenantHierarchyPlatformService>().MoveChildAsync(entry.TenantName, TenantHierarchyFixture.FirmB));
        }
        finally
        {
            await _fixture.Host.ShellHost.UpdateShellSettingsAsync(_fixture.Host.GetSettings(Parent).AsRunning());
        }

        await _fixture.Host.InTenantAsync(TenantHierarchyFixture.FirmB, services => services.GetRequiredService<ChildTenantManager>().ContinueInterruptedAsync());

        // Assert
        Assert.True(moved.Succeeded, moved.Error);
        Assert.False(await IsUserEnabledAsync(entry.TenantName, entry.BootstrapUserId));

        // Clean up from both parents.
        var movedId = _fixture.Host.GetSettings(entry.TenantName).GetHierarchyEntryId();
        await _fixture.Host.InTenantAsync(TenantHierarchyFixture.FirmB, async services =>
        {
            var manager = services.GetRequiredService<ChildTenantManager>();
            await manager.SuspendAsync(movedId);
            await manager.RemoveAsync(movedId);
        });
        await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantManager>().DismissAsync(entry.EntryId));
    }

    [Theory]
    [InlineData(ChildTenantStatus.Provisioning)]
    [InlineData(ChildTenantStatus.Failed)]
    public async Task AResumeThatStopsAfterTheSiteRuns_LeavesAnEntryTheMaintenanceFinishes(ChildTenantStatus status)
    {
        // Arrange
        var slug = NewSlug("stopped");
        var (entry, accountId) = await CreateSuspendedWithSetupAccountAsync(NewOwner(), slug, status);
        await ContinueInterruptedAsync();

        // Act: what is stored as soon as the site runs is what a process that stops then leaves behind.
        var stored = await _fixture.Host.InTenantAsync(Parent, async services =>
        {
            var resume = _fixture.Host.InTenantAsync(Parent, other => other.GetRequiredService<ChildTenantManager>().ResumeAsync(entry.EntryId));

            while (!resume.IsCompleted && !_fixture.Host.GetSettings(entry.TenantName).IsRunning())
            {
                await Task.Delay(1, TestContext.Current.CancellationToken);
            }

            var snapshot = await services.GetRequiredService<ChildTenantEntryStore>().FindByEntryIdAsync(entry.EntryId);
            var resumed = await resume;
            Assert.True(resumed.Succeeded, resumed.Error);

            return snapshot;
        });
        await SetBootstrapUserEnabledAsync(entry.TenantName, accountId);
        await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantEntryStore>().SaveAsync(stored));
        await ContinueInterruptedAsync();

        // Assert
        Assert.False(await IsUserEnabledAsync(entry.TenantName, accountId));
        Assert.Equal(ChildTenantStatus.Ready, (await FindBySlugAsync(slug)).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResumeTask_LiftsOnlyTheSuspensionItsWorkflowMade(bool isSuspendedAgainByPlatform)
    {
        // Arrange: the workflow suspends the child tenant. What this parent and its policy change afterwards keeps that.
        var slug = NewSlug("again");
        await RunCreateAsync(NewOwner(), slug);
        await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["TenantName"] = slug });
        var entry = await FindBySlugAsync(slug);
        await _fixture.Host.InTenantAsync(Parent, async services =>
        {
            var (result, _) = await services.GetRequiredService<ChildTenantManager>().UpdateAsync(entry.EntryId, "Renamed", slug, null);
            Assert.True(result.Succeeded, result.Error);
        });
        await UpdatePolicyAsync(_ => { });

        if (isSuspendedAgainByPlatform)
        {
            await _fixture.Host.ShellHost.UpdateShellSettingsAsync(_fixture.Host.GetSettings(entry.TenantName).AsRunning());
            await _fixture.Host.ShellHost.UpdateShellSettingsAsync(_fixture.Host.GetSettings(entry.TenantName).AsDisabled());
        }

        // Act
        var paid = await RunAsync(nameof(ResumeChildTenantTask), new JsonObject { ["TenantName"] = slug });

        // Assert
        Assert.Equal(isSuspendedAgainByPlatform, paid["Error"] is not null);
        Assert.Equal(!isSuspendedAgainByPlatform, _fixture.Host.GetSettings(entry.TenantName).IsRunning());
    }

    [Fact]
    public async Task ARetry_WhoseHostAnotherTenantTook_KeepsTheFailedEntry()
    {
        // Arrange
        var owner = NewOwner();
        var slug = NewSlug("host");
        var failed = await CreateWithoutSetupAsync(owner, slug);
        await UpdateEntryAsync(failed.EntryId, entry => entry.Status = ChildTenantStatus.Failed);
        await _fixture.Host.CreateTenantAsync($"taker{slug}".Replace("-", string.Empty, StringComparison.Ordinal), failed.Host);

        // Act
        var retried = await _fixture.Host.InTenantAsync(Parent, async services => (await services.GetRequiredService<ChildTenantManager>().RetryAsync(failed.EntryId)).Result);

        // Assert
        Assert.False(retried.Succeeded);
        Assert.Equal(failed.EntryId, Assert.Single(await ListByOwnerAsync(owner)).EntryId);
    }

    [Fact]
    public async Task ASetupThatStopsWaitingForTheFirstStart_IsBusy_AndTheTaskFinishesIt()
    {
        // Arrange
        var owner = NewOwner();
        var slug = NewSlug("slow");
        var created = await CreateWithoutSetupAsync(owner, slug);

        // Act
        var slow = await _fixture.Host.InTenantAsync(Parent, services =>
        {
            Assert.IsType<TenantHierarchyBroker>(services.GetRequiredService<ITenantHierarchyBroker>()).CallTimeout = TimeSpan.Zero;

            return services.GetRequiredService<ChildTenantManager>().SetupAsync(created.EntryId);
        });
        var statusAfterSlow = (await FindBySlugAsync(slug)).Status;
        var repeated = await RunCreateAsync(owner, slug);

        // Assert
        var events = await AuditTrailHelper.GetEventsAsync(_fixture.Host, Parent, created.EntryId);

        Assert.True(slow.IsBusy, slow.Error);
        Assert.Equal(ChildTenantStatus.Provisioning, statusAfterSlow);
        Assert.Null(repeated["Error"]);
        Assert.Equal(ChildTenantStatus.Ready, (await FindBySlugAsync(slug)).Status);
        Assert.DoesNotContain(HierarchyAuditEventNames.SetupFailed, events.Select(item => item.Event.Name));
    }

    [Fact]
    public async Task ADueRemovalOfASiteThatIsOnAgain_IsRecordedOnce_AndShownInTheList()
    {
        // Arrange: a platform administrator turned the site on during its grace period.
        var slug = NewSlug("onagain");
        await RunCreateAsync(NewOwner(), slug);
        await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["TenantName"] = slug });
        var entry = await FindBySlugAsync(slug);
        await UpdateEntryAsync(entry.EntryId, stored =>
        {
            stored.Status = ChildTenantStatus.PendingRemoval;
            stored.RetainUntilUtc = DateTime.UtcNow.AddMinutes(-1);
        });
        await _fixture.Host.ShellHost.UpdateShellSettingsAsync(_fixture.Host.GetSettings(entry.TenantName).AsRunning());

        // Act
        await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantManager>().RemoveDueAsync());
        await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantManager>().RemoveDueAsync());

        // Assert
        var events = await AuditTrailHelper.GetEventsAsync(_fixture.Host, Parent, entry.EntryId);
        var failure = Assert.Single(events, item => item.Event.Name == HierarchyAuditEventNames.RemovalFailed);
        using var admin = await SignInAsync(Admin);
        var list = await GetHtmlAsync(admin, $"{_parentAddress}/Admin/children?Options.Search={slug}");

        Assert.Contains("is on again", failure.Data.Details, StringComparison.Ordinal);
        Assert.Contains("Its site is on again, so it is not removed", list, StringComparison.Ordinal);
        Assert.True(_fixture.Host.GetSettings(entry.TenantName).IsRunning());
        Assert.Equal(ChildTenantStatus.PendingRemoval, (await FindBySlugAsync(slug)).Status);
    }

    // A site that was suspended after it started and before its setup account was turned off.
    private async Task<(ChildTenantEntry Entry, string AccountId)> CreateSuspendedWithSetupAccountAsync(RecordRef owner, string slug, ChildTenantStatus status)
    {
        await RunCreateAsync(owner, slug);
        var entry = await FindBySlugAsync(slug);
        var accountId = entry.BootstrapUserId;
        await SetBootstrapUserEnabledAsync(entry.TenantName, accountId);
        await RunAsync(nameof(SuspendChildTenantTask), new JsonObject { ["TenantName"] = slug });
        await UpdateEntryAsync(entry.EntryId, stored =>
        {
            stored.Status = status;
            stored.BootstrapUserId = null;
            stored.CreatedUtc = DateTime.UtcNow.AddHours(-1);
        });

        return (entry, accountId);
    }

    private Task<int> ContinueInterruptedAsync()
        => _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantManager>().ContinueInterruptedAsync());

    // What a creation leaves behind before its setup runs.
    private Task<ChildTenantEntry> CreateWithoutSetupAsync(RecordRef owner, string slug)
        => _fixture.Host.InTenantAsync(Parent, async services =>
        {
            var (result, entry) = await services.GetRequiredService<ChildTenantManager>().CreateAsync(new CreateChildTenantRequest
            {
                DisplayName = "Interrupted",
                Slug = slug,
                RecipeName = "Blank",
                Owner = owner,
            });
            Assert.True(result.Succeeded, result.Error);

            return entry;
        });

    private Task UpdateEntryAsync(string entryId, Action<ChildTenantEntry> change)
        => _fixture.Host.InTenantAsync(Parent, async services =>
        {
            var store = services.GetRequiredService<ChildTenantEntryStore>();
            var entry = await store.FindByEntryIdAsync(entryId);
            change(entry);
            await store.SaveAsync(entry);
        });

    private Task SetBootstrapUserEnabledAsync(string tenantName, string userId)
        => _fixture.Host.InTenantAsync(tenantName, async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var user = await session.Query<User, UserIndex>(index => index.UserId == userId).FirstOrDefaultAsync(TestContext.Current.CancellationToken);
            Assert.False(user.IsEnabled);
            user.IsEnabled = true;
            await session.SaveAsync(user, cancellationToken: TestContext.Current.CancellationToken);
        });

    private Task<bool> IsUserEnabledAsync(string tenantName, string userId)
        => _fixture.Host.InTenantAsync(tenantName, async services =>
            (await services.GetRequiredService<ISession>().Query<User, UserIndex>(index => index.UserId == userId).FirstOrDefaultAsync(TestContext.Current.CancellationToken)).IsEnabled);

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
                .WithDisplayName("Client")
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
