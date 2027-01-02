using System.Net;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Recipes;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.TenantHierarchy.IntegrationTests;

/// <summary>
/// Gives the child tenants of a real parent plans with different feature profiles, and shows that nobody in a child tenant can
/// change them. The tests use a parent of their own.
/// </summary>
[Collection(TenantHierarchyCollection.Name)]
public sealed class ChildTenantPlanTests : IAsyncLifetime
{
    private const string Parent = "planparent";
    private const string Forms = "OrchardCore.Forms";
    private const string Lists = "OrchardCore.Lists";

    private static readonly HierarchyActor _actor = new(null, "Test");
    private static readonly SemaphoreSlim _parentLock = new(1, 1);
    private static bool _parentReady;

    private readonly TenantHierarchyFixture _fixture;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantPlanTests"/> class.
    /// </summary>
    /// <param name="fixture">The shared hierarchy.</param>
    public ChildTenantPlanTests(TenantHierarchyFixture fixture)
    {
        _fixture = fixture;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        await _parentLock.WaitAsync(Token);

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
    public async Task TwoChildren_WithDifferentProfiles_CanTurnOnDifferentFeatures()
    {
        // Arrange
        var starter = await CreateAsync("starter", "no-forms");
        var pro = await CreateAsync("pro", "no-lists");

        // Act
        var starterFeatures = await GetAvailableAsync(starter.TenantName);
        var proFeatures = await GetAvailableAsync(pro.TenantName);
        var refused = await SetFeaturesAsync(starter.EntryId, Forms, enable: true);
        var allowed = await SetFeaturesAsync(pro.EntryId, Forms, enable: true);

        // Assert
        Assert.DoesNotContain(Forms, starterFeatures);
        Assert.Contains(Lists, starterFeatures);
        Assert.Contains(Forms, proFeatures);
        Assert.DoesNotContain(Lists, proFeatures);
        Assert.False(refused.Succeeded);
        Assert.True(allowed.Succeeded, allowed.Error);
        Assert.DoesNotContain(Forms, await GetEnabledAsync(starter.TenantName));
        Assert.Contains(Forms, await GetEnabledAsync(pro.TenantName));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("not-allowed")]
    [InlineData("no-forms,no-lists")]
    public async Task AProfile_ThatDoesNotExistOrIsNotAllowed_IsNeverWritten(string profile)
    {
        // Arrange
        var entry = await CreateAsync("refused", "no-forms");

        // Act
        var changes = await EnsurePlanAsync(entry, new ChildTenantPlan { Name = "Other", FeatureProfile = profile });
        var created = await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<IChildTenantProvisioner>().EnsureCreatedAsync(
            new CreateChildTenantRequest { DisplayName = "Bad", Slug = NewSlug("bad"), RecipeName = "Blank", CreationKey = Guid.NewGuid().ToString("N"), Plan = new ChildTenantPlan { FeatureProfile = profile } },
            _actor,
            Token));

        // Assert
        Assert.False(changes.Succeeded);
        Assert.False(created.Result.Succeeded);
        Assert.Equal("no-forms", _fixture.Host.GetSettings(entry.TenantName)["FeatureProfile"]);
        Assert.Equal("refused", _fixture.Host.GetSettings(entry.TenantName).GetChildTenantPlan()?.Name);
    }

    [Fact]
    public async Task ASmallerPlan_ListsWhatItNoLongerIncludes_AndTurnsNothingOff()
    {
        // Arrange
        var entry = await CreateAsync("downgrade", "no-lists");
        Assert.True((await SetFeaturesAsync(entry.EntryId, Forms, enable: true)).Succeeded);

        // Act
        var changes = await EnsurePlanAsync(entry, new ChildTenantPlan { Name = "Small", FeatureProfile = "no-forms" });
        var stillOn = await GetEnabledAsync(entry.TenantName);
        var listed = (await GetChildFeaturesAsync(entry.EntryId)).Where(feature => feature.IsOutsidePlan).Select(feature => feature.Id).ToList();
        var turnedOff = await SetFeaturesAsync(entry.EntryId, Forms, enable: false);
        var turnedOn = await SetFeaturesAsync(entry.EntryId, Forms, enable: true);

        // Assert
        Assert.True(changes.Succeeded, changes.GetError());
        Assert.Equal([Forms], Assert.Single(changes.Items).FeaturesOutsidePlan);
        Assert.Contains(Forms, stillOn);
        Assert.Equal([Forms], listed);
        Assert.True(turnedOff.Succeeded, turnedOff.Error);
        Assert.False(turnedOn.Succeeded);
        Assert.DoesNotContain(Forms, await GetEnabledAsync(entry.TenantName));
    }

    [Fact]
    public async Task AChildAdministrator_CanNotChangeThePlan()
    {
        // Arrange
        var entry = await CreateAsync("locked", "no-forms");
        var before = _fixture.Host.GetSettings(entry.TenantName).GetChildTenantPlan();

        // Act: everything an administrator of the child tenant can run is a recipe or a page of that tenant.
        await _fixture.Host.InTenantAsync(entry.TenantName, services => OrchardTestHost.RunRecipeAsync(services, new JsonObject
        {
            ["name"] = "PlanAttempt",
            ["steps"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "Settings",
                    ["TenantHierarchy"] = new JsonObject { ["Plan"] = new JsonObject { ["Name"] = "Enterprise" } },
                    ["FeatureProfile"] = "no-lists",
                },
                new JsonObject
                {
                    ["name"] = "feature",
                    ["enable"] = new JsonArray(Forms),
                }),
        }));
        var ownStep = await Record.ExceptionAsync(() => _fixture.Host.InTenantAsync(entry.TenantName, services => OrchardTestHost.RunRecipeAsync(services, PlanRecipe(entry, new JsonObject { ["Name"] = "Enterprise" }))));

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{_fixture.Host.Port}") };
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/tenants/edit") { Content = new StringContent($$"""{ "Name": "{{entry.TenantName}}", "FeatureProfiles": ["no-lists"] }""", System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Host = entry.Host;
        using var response = await client.SendAsync(request, Token);

        // Assert
        var after = _fixture.Host.GetSettings(entry.TenantName).GetChildTenantPlan();

        Assert.True(ChildTenantPlan.AreSame(before, after), ownStep?.Message);
        Assert.Equal("locked", after.Name);
        Assert.DoesNotContain(Forms, await GetEnabledAsync(entry.TenantName));
        Assert.False(response.IsSuccessStatusCode);
        Assert.NotEqual(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public async Task RecipeStep_SetsThePlanOfAChild()
    {
        // Arrange
        var entry = await CreateAsync("recipe", "no-forms");
        var plan = new JsonObject
        {
            ["Name"] = "Pro",
            ["FeatureProfile"] = "No lists",
            ["Limits"] = new JsonObject { ["Storage"] = 5 },
            ["Exceptions"] = new JsonArray(new JsonObject { ["Kind"] = "Storage", ["Limit"] = 9, ["EndsOn"] = "2027-02-28", ["Reason"] = "Import" }),
        };

        // Act
        await _fixture.Host.InTenantAsync(Parent, services => OrchardTestHost.RunRecipeAsync(services, PlanRecipe(entry, plan)));

        // Assert: the name of the profile was turned into its identifier.
        var written = _fixture.Host.GetSettings(entry.TenantName).GetChildTenantPlan();

        Assert.Equal("Pro", written.Name);
        Assert.Equal("no-lists", written.FeatureProfile);
        Assert.Equal(5, written.Limits["Storage"]);
        Assert.Equal(new DateOnly(2027, 2, 28), Assert.Single(written.Exceptions).EndsOn);
    }

    private static JsonObject PlanRecipe(ChildTenantEntry entry, JsonObject plan)
        => new()
        {
            ["name"] = "ChildPlansTest",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = TenantHierarchyConstants.Recipes.ChildPlans,
                [ChildPlansStep.EntriesName] = new JsonArray(new JsonObject { ["ChildSlug"] = entry.Slug, ["Plan"] = plan }),
            }),
        };

    private async Task CreateParentAsync()
    {
        await _fixture.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();
            string[] wanted = ["OrchardCore.Tenants.FeatureProfiles", "OrchardCore.Recipes.Core"];
            await features.EnableFeaturesAsync((await features.GetAvailableFeaturesAsync()).Where(feature => wanted.Contains(feature.Id)), force: true);
        });
        await _fixture.Host.InTenantAsync(ShellSettings.DefaultShellName, services => OrchardTestHost.RunRecipeAsync(services, new JsonObject
        {
            ["name"] = "Profiles",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "FeatureProfiles",
                ["FeatureProfiles"] = new JsonObject
                {
                    ["no-forms"] = Profile("no-forms", "No forms", Forms),
                    ["no-lists"] = Profile("no-lists", "No lists", Lists),
                    ["not-allowed"] = Profile("not-allowed", "Not allowed", "None"),
                },
            }),
        }));

        await _fixture.Host.CreateTenantAsync(Parent, $"{Parent}.localhost");
        await _fixture.Host.SetupTenantAsync(Parent, "Blank", "manager", _fixture.Password);
        await _fixture.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var platform = services.GetRequiredService<TenantHierarchyPlatformService>();
            var (_, missing) = await platform.MakeParentAsync(Parent, Parent, "Plan Parent", new ParentTenantPolicy { FeatureProfiles = ["missing"] });
            Assert.Contains(nameof(ParentTenantPolicy.FeatureProfiles), missing.Keys);

            var (made, errors) = await platform.MakeParentAsync(Parent, Parent, "Plan Parent", new ParentTenantPolicy { FeatureProfiles = ["no-forms", "No lists"] });
            Assert.True(made.Succeeded, $"{made.Error} {string.Join(' ', errors.Values)}");
        });

        static JsonObject Profile(string id, string name, string excluded)
            => new()
            {
                ["Id"] = id,
                ["Name"] = name,
                ["FeatureRules"] = new JsonArray(
                    new JsonObject { ["Rule"] = "Exclude", ["Expression"] = excluded }),
            };
    }

    private async Task<ChildTenantEntry> CreateAsync(string name, string profile)
    {
        var created = await _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<IChildTenantProvisioner>().EnsureCreatedAsync(
            new CreateChildTenantRequest
            {
                DisplayName = name,
                Slug = NewSlug(name),
                RecipeName = "Blank",
                CreationKey = Guid.NewGuid().ToString("N"),
                Plan = new ChildTenantPlan { Name = name, FeatureProfile = profile },
            },
            _actor,
            Token));

        Assert.True(created.Result.Succeeded, created.Result.Error);

        return created.Entry;
    }

    private Task<ChildTenantChanges> EnsurePlanAsync(ChildTenantEntry entry, ChildTenantPlan plan)
        => _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<IChildTenantProvisioner>()
            .EnsurePlanAsync(new ChildTenantTarget(entry.Slug, default(RecordRef)), plan, _actor, Token));

    private Task<TenantHierarchyResult> SetFeaturesAsync(string entryId, string featureId, bool enable)
        => _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantManager>().SetFeaturesAsync(entryId, [featureId], enable));

    private Task<IReadOnlyList<ChildFeatureInfo>> GetChildFeaturesAsync(string entryId)
        => _fixture.Host.InTenantAsync(Parent, services => services.GetRequiredService<ITenantHierarchyBroker>().GetChildFeaturesAsync(entryId));

    private Task<List<string>> GetAvailableAsync(string tenantName)
        => _fixture.Host.InTenantAsync(tenantName, async services =>
            (await services.GetRequiredService<IShellFeaturesManager>().GetAvailableFeaturesAsync()).Select(feature => feature.Id).ToList());

    private Task<List<string>> GetEnabledAsync(string tenantName)
        => _fixture.Host.InTenantAsync(tenantName, async services =>
            (await services.GetRequiredService<IShellFeaturesManager>().GetEnabledFeaturesAsync()).Select(feature => feature.Id).ToList());

    private static string NewSlug(string prefix)
        => string.Concat(prefix, Guid.NewGuid().ToString("N").AsSpan(0, 8));
}
