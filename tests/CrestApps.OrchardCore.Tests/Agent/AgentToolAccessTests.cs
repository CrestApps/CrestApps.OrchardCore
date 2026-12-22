using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Agent.AuditTrail;
using CrestApps.OrchardCore.AI.Agent.ChatSessions;
using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.Deployment;
using CrestApps.OrchardCore.AI.Agent.DataSources;
using CrestApps.OrchardCore.AI.Agent.Media;
using CrestApps.OrchardCore.AI.Agent.Memory;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using CrestApps.OrchardCore.AI.Agent.Queries;
using CrestApps.OrchardCore.AI.Agent.RecordTools;
using CrestApps.OrchardCore.AI.Agent.Search;
using CrestApps.OrchardCore.AI.Agent.Settings;
using CrestApps.OrchardCore.AI.Agent.ToolInstances;
using CrestApps.OrchardCore.AI.Agent.Users;
using CrestApps.OrchardCore.AI.Agent.Workflows;
using CrestApps.OrchardCore.Tests.Agent.Media;
using CrestApps.OrchardCore.Tests.Agent.Records;
using CrestApps.OrchardCore.Tests.Agent.Users;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.AuditTrail.Models;
using OrchardCore.AuditTrail.Services;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Builders;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Indexing;
using OrchardCore.Indexing.Models;
using OrchardCore.Queries;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Agent;

/// <summary>
/// Who may call the AI Agent tools whose answer depends on the record or the arguments of the call. The tools that need one
/// permission are in <c>docs/engineering/ai/tool-access-rules.md</c>, which a test keeps in step with the code.
/// </summary>
public sealed class AgentToolAccessTests
{
    [Theory]
    [InlineData(SaveUserTool.TheName, "EditUsers")]
    [InlineData(DeleteUserTool.TheName, "DeleteUsers")]
    [InlineData(GetUserTool.TheName, "View Users")]
    public async Task AUserTool_AsksForThePermissionOnThatUser(string toolName, string permission)
    {
        // Arrange: the caller may do this to Jane only.
        var harness = new UserRoleToolHarness();
        harness.Authorize = (asked, resource) => asked.Name != permission || (resource as User)?.UserId == harness.Jane.UserId;
        using var services = harness.Build();

        // Act
        var jane = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["userId"] = harness.Jane.UserId });
        var sam = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["userId"] = harness.Sam.UserId });
        var missing = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["userId"] = "nobody" });

        // Assert
        Assert.True(jane.IsAllowed);
        Assert.False(sam.IsAllowed);
        Assert.Equal(sam.Reason.Replace(harness.Sam.UserId, "nobody", StringComparison.Ordinal), missing.Reason);
    }

    [Fact]
    public async Task EditingYourOwnAccount_NeedsThePermissionForThatToo()
    {
        // Arrange
        var harness = new UserRoleToolHarness { Authorize = (permission, _) => permission != UsersPermissions.EditOwnUser };
        using var services = harness.Build();

        // Act
        var own = await AIToolAccessTestServices.DecideAsync(SaveUserTool.TheName, services, new() { ["userId"] = harness.Caller.UserId });
        var other = await AIToolAccessTestServices.DecideAsync(SaveUserTool.TheName, services, new() { ["userId"] = harness.Jane.UserId });

        // Assert
        Assert.False(own.IsAllowed);
        Assert.True(other.IsAllowed);
    }

    [Fact]
    public async Task ChangingTheRolesOfAUser_NeedsToAssignEachRole()
    {
        // Arrange: the caller may edit users and assign Editor only.
        var harness = new UserRoleToolHarness { Authorize = (permission, resource) => permission.Name != "AssignRoleToUsers" || (resource as IRole)?.RoleName == "Editor" };
        using var services = harness.Build();

        // Act
        var editor = await AIToolAccessTestServices.DecideAsync(SetUserRolesTool.TheName, services, new() { ["userId"] = harness.Jane.UserId, ["add"] = new[] { "editor" } });
        var administrator = await AIToolAccessTestServices.DecideAsync(SetUserRolesTool.TheName, services, new() { ["userId"] = harness.Jane.UserId, ["add"] = new[] { "Administrator" } });
        var removed = await AIToolAccessTestServices.DecideAsync(SetUserRolesTool.TheName, services, new() { ["userId"] = harness.Jane.UserId, ["add"] = new[] { "Editor" }, ["remove"] = new[] { "Author" } });

        // Assert
        Assert.True(editor.IsAllowed);
        Assert.False(administrator.IsAllowed);
        Assert.False(removed.IsAllowed);
    }

    [Fact]
    public async Task ChangingSeveralAccounts_IsRefusedAsAWhole_WhenOneIsOutOfReach()
    {
        // Arrange
        var harness = new UserRoleToolHarness();
        harness.Authorize = (_, resource) => (resource as User)?.UserId != harness.Sam.UserId;
        using var services = harness.Build();

        // Act
        var allowed = await AIToolAccessTestServices.DecideAsync(SetUserAccountStateTool.TheName, services, new() { ["userIds"] = new[] { harness.Jane.UserId } });
        var refused = await AIToolAccessTestServices.DecideAsync(SetUserAccountStateTool.TheName, services, new() { ["userIds"] = new[] { harness.Jane.UserId, harness.Sam.UserId } });

        // Assert
        Assert.True(allowed.IsAllowed);
        Assert.False(refused.IsAllowed);
    }

    [Fact]
    public async Task ChangingAccounts_IsRefused_ForAPersonWhoMayOnlyEditTheirOwn()
    {
        // Arrange
        var harness = new UserRoleToolHarness();
        harness.Authorize = (permission, resource) => permission.Name != "EditUsers" || (resource as User)?.UserId == harness.Caller.UserId;
        using var services = harness.Build();

        // Act & Assert
        Assert.False((await AIToolAccessTestServices.DecideAsync(SetUserAccountStateTool.TheName, services, new() { ["userIds"] = new[] { harness.Caller.UserId } })).IsAllowed);
    }

    [Theory]
    [InlineData("twoFactor", true)]
    [InlineData(" AuthenticatorApp ", false)]
    public async Task ResettingTheAuthenticatorApp_NeedsToEditTheUser(string factor, bool expected)
    {
        // Arrange
        var harness = new UserRoleToolHarness { Authorize = (permission, _) => permission.Name != "EditUsers" };
        using var services = harness.Build();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(ResetUserSignInFactorsTool.TheName, services, new() { ["userId"] = harness.Jane.UserId, ["factors"] = new[] { factor } });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Fact]
    public async Task EverybodyMaySeeTheirOwnAccount()
    {
        // Arrange
        var harness = new UserRoleToolHarness { Authorize = (permission, _) => permission.Name != "View Users" };
        using var services = harness.Build();

        // Act & Assert
        Assert.True((await AIToolAccessTestServices.DecideAsync(GetUserTool.TheName, services, new() { ["userName"] = harness.Caller.UserName })).IsAllowed);
        Assert.False((await AIToolAccessTestServices.DecideAsync(GetUserTool.TheName, services, new() { ["userName"] = harness.Jane.UserName })).IsAllowed);
    }

    [Theory]
    [InlineData("ViewRoles")]
    [InlineData("View Users")]
    public async Task ExplainingTheAccessOfAUser_NeedsToSeeTheRolesAndTheUser(string missing)
    {
        // Arrange
        var harness = new UserRoleToolHarness { Authorize = (permission, _) => permission.Name != missing };
        using var refused = harness.Build();
        using var allowed = new UserRoleToolHarness().Build();

        // Act & Assert
        Assert.False((await AIToolAccessTestServices.DecideAsync(ExplainUserAccessTool.TheName, refused, new() { ["userId"] = harness.Jane.UserId })).IsAllowed);
        Assert.True((await AIToolAccessTestServices.DecideAsync(ExplainUserAccessTool.TheName, allowed, new() { ["userId"] = harness.Jane.UserId })).IsAllowed);
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData(AgentToolTestContext.UserId, "ViewOwnUserAuditTrailEvents", true)]
    [InlineData("somebody", "ViewOwnUserAuditTrailEvents", false)]
    [InlineData("somebody", "ViewUserAuditTrailEvents", true)]
    public async Task AnAuditTrailEventAboutAUser_NeedsThePermissionForThoseEvents(string userId, string held, bool expected)
    {
        // Arrange
        var auditTrailEvent = new AuditTrailEvent { EventId = "event-1" };

        if (userId is not null)
        {
            auditTrailEvent.Properties["AuditTrailUserEvent"] = new JsonObject { ["UserId"] = userId };
        }

        var manager = new Mock<IAuditTrailManager>();
        manager.Setup(auditTrail => auditTrail.GetEventAsync("event-1")).ReturnsAsync(auditTrailEvent);
        using var services = CreateServices(permission => permission.Name == "ViewAuditTrail" || permission.Name == held, collection => collection.AddSingleton(manager.Object));

        // Act & Assert
        Assert.Equal(expected, (await AIToolAccessTestServices.DecideAsync(GetAuditTrailEventTool.TheName, services, new() { ["eventId"] = "event-1" })).IsAllowed);
    }

    [Theory]
    [InlineData(ListMediaFilesTool.TheName, "path", "private")]
    [InlineData(GetMediaFileTool.TheName, "path", "private/a.png")]
    [InlineData(ImportMediaFromUrlTool.TheName, "folder", "private")]
    [InlineData(DeleteMediaTool.TheName, "paths", "open/a.png|private/a.png")]
    [InlineData(MoveMediaFilesTool.TheName, "files", "open/a.png>private/a.png")]
    [InlineData(MoveMediaFilesTool.TheName, "files", "private/a.png>open/a.png")]
    public async Task AMediaTool_AsksForEveryFolderItTouches(string toolName, string argument, string value)
    {
        // Arrange
        var harness = new MediaToolHarness { Authorize = (permission, resource) => permission.Name != "ManageMediaFolder" || resource?.ToString().StartsWith("private", StringComparison.Ordinal) != true };
        using var services = harness.Build();

        // Act
        var refused = await AIToolAccessTestServices.DecideAsync(toolName, services, MediaArguments(argument, value));
        var allowed = await AIToolAccessTestServices.DecideAsync(toolName, services, MediaArguments(argument, value.Replace("private", "public", StringComparison.Ordinal)));

        // Assert
        Assert.False(refused.IsAllowed);
        Assert.True(allowed.IsAllowed);
    }

    [Fact]
    public async Task ListingTheWholeMediaLibrary_LeavesOutTheFoldersOfOtherUsers()
    {
        // Arrange: the caller manages the normal folders and their own, not the ones of other users.
        var harness = new MediaToolHarness { Authorize = (permission, resource) => permission.Name != "ManageMediaFolder" || resource?.ToString() != "_Users/other" };
        harness.Store.AddFile("open/a.txt").AddFile("_Users/other/b.txt");
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new ListMediaFilesTool(), services, new() { ["recursive"] = true });

        // Assert
        Assert.Contains("open/a.txt", result, StringComparison.Ordinal);
        Assert.DoesNotContain("other", result, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://example.com/logo.png", null, true)]
    [InlineData("https://example.com/logo.svg", null, false)]
    [InlineData("https://example.com/logo.png", "logo.svg", false)]
    [InlineData("https://example.com/logo.svg/", null, false)]
    [InlineData("https://example.com/logo.png", "logo.svg ", false)]
    [InlineData("https://example.com/logo.png", "logo.svg/", false)]
    public async Task StoringAFileWithARestrictedExtension_NeedsThePermissionForIt(string url, string fileName, bool expected)
    {
        // Arrange
        var harness = new MediaToolHarness { Authorize = (permission, _) => permission.Name != "UploadRestrictedMedia" };
        harness.MediaOptions.RestrictedFileExtensions = new HashSet<string>([".svg"], StringComparer.OrdinalIgnoreCase);
        using var services = harness.Build();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(ImportMediaFromUrlTool.TheName, services, new() { ["url"] = url, ["fileName"] = fileName });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [InlineData(ListRecordsTool.TheName, RecordToolHarness.Kind, "ViewTestRecords", true)]
    [InlineData(GetRecordTool.TheName, " TESTRECORD ", "ViewTestRecords", true)]
    [InlineData(GetRecordTool.TheName, RecordToolHarness.Kind, "SomethingElse", false)]
    [InlineData(SaveRecordTool.TheName, RecordToolHarness.Kind, "ViewTestRecords", false)]
    [InlineData(DeleteRecordTool.TheName, RecordToolHarness.Kind, "ViewTestRecords", false)]
    [InlineData(SaveRecordTool.TheName, RecordToolHarness.Kind, "ViewTestRecords,ManageTestRecords", true)]
    [InlineData(DeleteRecordTool.TheName, RecordToolHarness.Kind, "ViewTestRecords,ManageTestRecords", true)]
    [InlineData(ListRecordsTool.TheName, null, "ViewTestRecords", true)]
    [InlineData(ListRecordsTool.TheName, "unknown", "SomethingElse", false)]
    public async Task ARecordTool_AsksForThePermissionOfTheKind(string toolName, string kind, string held, bool expected)
    {
        // Arrange
        var permissions = held.Split(',');
        using var services = new RecordToolHarness { Authorize = (permission, _) => permissions.Contains(permission.Name) }.Build();

        // Act & Assert
        Assert.Equal(expected, (await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["kind"] = kind })).IsAllowed);
    }

    [Theory]
    [InlineData(GetSiteSettingsTool.TheName)]
    [InlineData(UpdateSiteSettingsTool.TheName)]
    public async Task ASettingsTool_AsksForThePermissionOfThePage(string toolName)
    {
        // Arrange
        using var services = AgentToolTestContext.CreateServices(authorize: (permission, resource) => permission.Name == "ManageResourceSettings" && resource as string == "email").AddOptions().BuildServiceProvider();

        // Act & Assert
        Assert.True((await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["groupId"] = " email " })).IsAllowed);
        Assert.False((await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["groupId"] = "general" })).IsAllowed);
        Assert.False((await AIToolAccessTestServices.DecideAsync(toolName, services)).IsAllowed);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(AgentToolTestContext.UserId, true)]
    [InlineData("somebody", false)]
    public async Task ChangingAToolInstance_OfSomebodyElse_NeedsOneMorePermission(string ownerId, bool expected)
    {
        // Arrange
        var instances = new Mock<ISourceCatalogManager<AIToolInstance>>();
        instances.Setup(catalog => catalog.FindByIdAsync("instance-1", It.IsAny<CancellationToken>())).ReturnsAsync(new AIToolInstance { ItemId = "instance-1", OwnerId = ownerId });
        using var services = CreateServices(permission => permission.Name == "ManageAIToolInstances", collection => collection.AddSingleton(instances.Object));

        // Act
        var save = await AIToolAccessTestServices.DecideAsync(SaveAIToolInstanceTool.TheName, services, new() { ["instanceId"] = "instance-1" });
        var delete = await AIToolAccessTestServices.DecideAsync(DeleteAIToolInstanceTool.TheName, services, new() { ["instanceIds"] = new[] { "other", "instance-1" } });

        // Assert
        Assert.Equal(expected, save.IsAllowed);
        Assert.Equal(expected, delete.IsAllowed);
    }

    [Fact]
    public async Task RunningAQuery_AsksForThePermissionOfThatQuery()
    {
        // Arrange
        var queries = new Mock<IQueryManager>();
        queries.Setup(manager => manager.GetQueryAsync(It.IsIn("Orders", "Secrets"))).ReturnsAsync((string name) => new Query { Name = name });
        using var services = CreateServices(permission => permission.Name.EndsWith("_Orders", StringComparison.Ordinal), collection => collection.AddSingleton(queries.Object));

        // Act & Assert
        Assert.True((await AIToolAccessTestServices.DecideAsync(RunQueryTool.TheName, services, new() { ["name"] = " Orders " })).IsAllowed);
        Assert.False((await AIToolAccessTestServices.DecideAsync(RunQueryTool.TheName, services, new() { ["name"] = "Secrets" })).IsAllowed);
        Assert.False((await AIToolAccessTestServices.DecideAsync(RunQueryTool.TheName, services, new() { ["name"] = "Missing" })).IsAllowed);
    }

    [Fact]
    public async Task SearchingAnIndex_AsksForThePermissionOnThatIndex()
    {
        // Arrange
        var blog = new IndexProfile { Name = "blog" };
        var users = new IndexProfile { Name = "users" };
        var indexes = new Mock<IIndexProfileManager>();
        indexes.Setup(manager => manager.FindByNameAsync("blog")).ReturnsAsync(blog);
        indexes.Setup(manager => manager.FindByNameAsync("users")).ReturnsAsync(users);
        using var services = AgentToolTestContext.CreateServices(authorize: (_, resource) => ReferenceEquals(resource, blog))
            .AddSingleton(indexes.Object)
            .AddSingleton(Mock.Of<ISiteService>())
            .BuildServiceProvider();

        // Act & Assert
        Assert.True((await AIToolAccessTestServices.DecideAsync(SearchIndexTool.TheName, services, new() { ["index"] = "blog" })).IsAllowed);
        Assert.False((await AIToolAccessTestServices.DecideAsync(SearchIndexTool.TheName, services, new() { ["index"] = "users" })).IsAllowed);
    }

    [Theory]
    [InlineData("retry", false)]
    [InlineData(" Restart ", true)]
    [InlineData(null, false)]
    public async Task RunningWorkflowInstancesAgain_NeedsToExecuteWorkflows_UnlessTheyRestart(string mode, bool expected)
    {
        // Arrange
        using var services = CreateServices(permission => permission.Name == "ManageWorkflows");

        // Act & Assert
        Assert.Equal(expected, (await AIToolAccessTestServices.DecideAsync(RerunWorkflowInstancesTool.TheName, services, new() { ["mode"] = mode })).IsAllowed);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task SavingADataSource_WithADataConnection_NeedsToManageThoseConnections(bool withConnection, bool expected)
    {
        // Arrange
        using var services = CreateServices(permission => permission.Name == "ManageAIDataSources");
        var arguments = new Dictionary<string, object>();

        if (withConnection)
        {
            arguments["dataConnectionId"] = "connection-1";
        }

        // Act & Assert
        Assert.Equal(expected, (await AIToolAccessTestServices.DecideAsync(SaveAIDataSourceTool.TheName, services, arguments)).IsAllowed);
    }

    [Fact]
    public async Task ClearingTheMemory_OfSomebodyElse_NeedsThePermissionForOthers()
    {
        // Arrange
        var harness = new UserRoleToolHarness { Authorize = (permission, _) => permission.Name == "ClearAIMemory" };
        using var services = harness.Build();

        // Act & Assert
        Assert.True((await AIToolAccessTestServices.DecideAsync(ClearAIUserMemoryTool.TheName, services)).IsAllowed);
        Assert.True((await AIToolAccessTestServices.DecideAsync(ClearAIUserMemoryTool.TheName, services, new() { ["userId"] = harness.Caller.UserId })).IsAllowed);
        Assert.False((await AIToolAccessTestServices.DecideAsync(ClearAIUserMemoryTool.TheName, services, new() { ["userId"] = harness.Jane.UserId })).IsAllowed);
        Assert.False((await AIToolAccessTestServices.DecideAsync(ClearAIUserMemoryTool.TheName, services, new() { ["userName"] = "nobody" })).IsAllowed);
    }

    [Theory]
    [InlineData("toolNames", "allowedTool", true)]
    [InlineData("toolNames", "otherTool", false)]
    [InlineData("toolInstanceNames", "otherInstance", false)]
    public async Task AddingAToolToAProfile_NeedsToBeAllowedToPickIt(string argument, string name, bool expected)
    {
        // Arrange
        var profiles = new AIConfiguration.InMemoryProfileManager();
        profiles.Add(new AIProfile { ItemId = "profile-1", Name = "support" });
        var instances = new Mock<global::CrestApps.OrchardCore.AI.Core.Services.IAIToolInstanceAccessor>();
        instances.Setup(accessor => accessor.GetAllInstancesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new AIToolInstance { ItemId = "instance-1", Name = "otherInstance" }]);
        var evaluator = new Mock<IAIToolAccessEvaluator>();
        evaluator.Setup(access => access.IsAuthorizedAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), "allowedTool")).ReturnsAsync(true);
        using var services = CreateServices(permission => permission.Name != "AccessAnyAITool", collection =>
        {
            collection
                .AddSingleton<global::CrestApps.Core.AI.Profiles.IAIProfileManager>(profiles)
                .AddSingleton(instances.Object)
                .AddSingleton(evaluator.Object);
            collection.AddCoreAITool<NamedStubTool>("allowedTool").WithTitle("Allowed").AnonymousSafe().Selectable();
            collection.AddCoreAITool<NamedStubTool>("otherTool").WithTitle("Other").AnonymousSafe().Selectable();
        });

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(SetAIProfileCapabilitiesTool.TheName, services, new() { ["profileId"] = "profile-1", [argument] = new[] { name } });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Fact]
    public async Task SettingAProfilesCapabilities_RefusesRemovingWhatTheCallerMayNotPick_AndAddingAnAgentTheyMayNotUse()
    {
        // Arrange: otherTool was chosen by someone with more access, and the caller may use no agent: billing keeps its
        // default rule, its own permission, which the caller doesn't hold.
        var profiles = new AIConfiguration.InMemoryProfileManager();
        var profile = new AIProfile { ItemId = "profile-1", Name = "support" };
        profile.Put(new FunctionInvocationMetadata { Names = ["otherTool", "allowedTool"] });
        profiles.Add(profile);
        profiles.Add(new AIProfile { ItemId = "agent-1", Name = "billing", Type = AIProfileType.Agent });
        var instances = new Mock<global::CrestApps.OrchardCore.AI.Core.Services.IAIToolInstanceAccessor>();
        instances.Setup(accessor => accessor.GetAllInstancesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var evaluator = new Mock<IAIToolAccessEvaluator>();
        evaluator.Setup(access => access.IsAuthorizedAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), "allowedTool")).ReturnsAsync(true);
        using var services = CreateServices(permission => permission.Name is not ("AccessAnyAITool" or "AccessAnyAIAgent") && !permission.Name.StartsWith("AccessAIAgent", StringComparison.Ordinal), collection =>
        {
            collection
                .AddSingleton<global::CrestApps.Core.AI.Profiles.IAIProfileManager>(profiles)
                .AddSingleton(instances.Object)
                .AddSingleton(evaluator.Object);
            collection.AddCoreAITool<NamedStubTool>("allowedTool").WithTitle("Allowed").AnonymousSafe().Selectable();
            collection.AddCoreAITool<NamedStubTool>("otherTool").WithTitle("Other").AnonymousSafe().Selectable();
        });

        // Act
        var removesOther = await AIToolAccessTestServices.DecideAsync(SetAIProfileCapabilitiesTool.TheName, services, new() { ["profileId"] = "profile-1", ["toolNames"] = new[] { "allowedTool" } });
        var keepsOther = await AIToolAccessTestServices.DecideAsync(SetAIProfileCapabilitiesTool.TheName, services, new() { ["profileId"] = "profile-1", ["toolNames"] = new[] { "otherTool" } });
        var addsAgent = await AIToolAccessTestServices.DecideAsync(SetAIProfileCapabilitiesTool.TheName, services, new() { ["profileId"] = "profile-1", ["agentNames"] = new[] { "billing" } });

        // Assert
        Assert.False(removesOther.IsAllowed);
        Assert.True(keepsOther.IsAllowed);
        Assert.False(addsAgent.IsAllowed);
    }

    [Fact]
    public async Task RestoringAProfileVersion_RefusesAVersionThatDropsWhatTheCallerMayNotPick()
    {
        // Arrange: otherTool was added after version 1 by someone with more access.
        var profiles = new AIConfiguration.InMemoryProfileManager();
        var profile = new AIProfile { ItemId = "profile-1", Name = "support" };
        profile.Put(new FunctionInvocationMetadata { Names = ["otherTool", "allowedTool"] });
        profiles.Add(profile);
        var older = new AIProfile { ItemId = "profile-1", Name = "support" };
        older.Put(new FunctionInvocationMetadata { Names = ["allowedTool"] });
        var same = new AIProfile { ItemId = "profile-1", Name = "support" };
        same.Put(new FunctionInvocationMetadata { Names = ["otherTool", "allowedTool"] });
        var versions = new List<AIProfileVersion>
        {
            new() { ItemId = "version-1", ProfileId = "profile-1", Version = 1, Snapshot = older },
            new() { ItemId = "version-2", ProfileId = "profile-1", Version = 2, Snapshot = same },
        };
        var versionStore = new Mock<global::CrestApps.Core.AI.Profiles.IAIProfileVersionStore>();
        versionStore.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => versions.FirstOrDefault(version => version.ItemId == id));
        var instances = new Mock<global::CrestApps.OrchardCore.AI.Core.Services.IAIToolInstanceAccessor>();
        instances.Setup(accessor => accessor.GetAllInstancesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var evaluator = new Mock<IAIToolAccessEvaluator>();
        evaluator.Setup(access => access.IsAuthorizedAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), "allowedTool")).ReturnsAsync(true);
        using var services = CreateServices(permission => permission.Name is not ("AccessAnyAITool" or "AccessAIAgent"), collection =>
        {
            collection
                .AddSingleton<global::CrestApps.Core.AI.Profiles.IAIProfileManager>(profiles)
                .AddSingleton(versionStore.Object)
                .AddSingleton(instances.Object)
                .AddSingleton(evaluator.Object);
            collection.AddCoreAITool<NamedStubTool>("allowedTool").WithTitle("Allowed").AnonymousSafe().Selectable();
            collection.AddCoreAITool<NamedStubTool>("otherTool").WithTitle("Other").AnonymousSafe().Selectable();
        });

        // Act
        var dropsOther = await AIToolAccessTestServices.DecideAsync(RestoreAIProfileVersionTool.TheName, services, new() { ["profileId"] = "profile-1", ["versionId"] = "version-1" });
        var keepsOther = await AIToolAccessTestServices.DecideAsync(RestoreAIProfileVersionTool.TheName, services, new() { ["profileId"] = "profile-1", ["versionId"] = "version-2" });

        // Assert
        Assert.False(dropsOther.IsAllowed);
        Assert.True(keepsOther.IsAllowed);
    }

    [Theory]
    [InlineData("a.svg ")]
    [InlineData("a.svg/")]
    [InlineData(" a.SVG")]
    public async Task MovingAFileToARestrictedExtension_NeedsThePermissionForIt_HoweverTheNameIsWritten(string newName)
    {
        // Arrange
        var harness = new MediaToolHarness { Authorize = (permission, _) => permission.Name != "UploadRestrictedMedia" };
        harness.MediaOptions.RestrictedFileExtensions = new HashSet<string>([".svg"], StringComparer.OrdinalIgnoreCase);
        using var services = harness.Build();
        var files = JsonNode.Parse($$"""[{ "path": "open/a.txt", "newPath": "open/{{newName}}" }]""");

        // Act & Assert
        Assert.False((await AIToolAccessTestServices.DecideAsync(MoveMediaFilesTool.TheName, services, new() { ["files"] = files })).IsAllowed);
    }

    [Fact]
    public async Task ARecursiveMediaList_LeavesOutTheFoldersTheCallerMayNotManage_WithoutNamingThem()
    {
        // Arrange
        var harness = new MediaToolHarness { Authorize = (permission, resource) => permission.Name != "ManageMediaFolder" || resource?.ToString().StartsWith("open/private", StringComparison.Ordinal) != true };
        harness.Store.AddFile("open/a.txt").AddFile("open/public/b.txt").AddFile("open/private/c.txt").AddFile("open/private/deep/d.txt");
        using var services = harness.Build();

        // Act
        var recursive = await AgentToolTestContext.InvokeCheckedAsync(new ListMediaFilesTool(), services, new() { ["path"] = "open", ["recursive"] = true });
        var fromThePrivateFolder = await AIToolAccessTestServices.DecideAsync(ListMediaFilesTool.TheName, services, new() { ["path"] = "open/private", ["recursive"] = true });

        // Assert
        Assert.Contains("open/a.txt", recursive, StringComparison.Ordinal);
        Assert.Contains("open/public/b.txt", recursive, StringComparison.Ordinal);
        Assert.DoesNotContain("private", recursive, StringComparison.Ordinal);
        Assert.False(fromThePrivateFolder.IsAllowed);
    }

    [Theory]
    [InlineData(ListDeploymentPlansTool.TheName, "ManageDeploymentPlan", "Export")]
    [InlineData(CreateOrUpdateContentTypeDefinitionsTool.TheName, "Import", "EditContentTypes")]
    [InlineData(CreateOrUpdateWorkflowTool.TheName, "Import", "ManageWorkflows")]
    public async Task ATool_WhoseAdminPageAsksForTwoPermissions_NeedsBoth(string toolName, string first, string second)
    {
        // Arrange
        using var both = CreateServices(permission => permission.Name == first || permission.Name == second);
        using var firstOnly = CreateServices(permission => permission.Name == first);
        using var secondOnly = CreateServices(permission => permission.Name == second);

        // Act & Assert
        Assert.True((await AIToolAccessTestServices.DecideAsync(toolName, both)).IsAllowed);
        Assert.False((await AIToolAccessTestServices.DecideAsync(toolName, firstOnly)).IsAllowed);
        Assert.False((await AIToolAccessTestServices.DecideAsync(toolName, secondOnly)).IsAllowed);
    }

    [Theory]
    [InlineData("session-1", true, true)]
    [InlineData("session-1", false, false)]
    [InlineData("missing", false, true)]
    public async Task DeletingAConversation_NeedsToChatWithItsProfile(string sessionId, bool mayChat, bool expected)
    {
        // Arrange
        var profile = new AIProfile { ItemId = "profile-1", Name = "support" };
        var sessions = new Mock<IAIChatSessionManager>();
        sessions.Setup(manager => manager.FindByIdAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(new AIChatSession { SessionId = "session-1", ProfileId = profile.ItemId });
        var profiles = new Mock<global::CrestApps.Core.AI.Profiles.IAIProfileManager>();
        profiles.Setup(manager => manager.FindByIdAsync(profile.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(profile);
        using var services = AgentToolTestContext.CreateServices(authorize: (permission, resource) => permission.Name == "DeleteChatSession" || (mayChat && ReferenceEquals(resource, profile)))
            .AddSingleton(sessions.Object)
            .AddSingleton(profiles.Object)
            .BuildServiceProvider();

        // Act & Assert
        Assert.Equal(expected, (await AIToolAccessTestServices.DecideAsync(DeleteAIConversationTool.TheName, services, new() { ["sessionId"] = sessionId })).IsAllowed);
    }

    [Theory]
    [InlineData("Article", true)]
    [InlineData("Invoice", false)]
    [InlineData(" Invoice ", false)]
    public async Task TheContentItemSchema_IsForTheContentTypesTheCallerMayEdit_HoweverTheTypesAreGiven(string contentType, bool expected)
    {
        // Arrange
        var definitions = new Mock<IContentDefinitionManager>();
        var article = new ContentTypeDefinitionBuilder().WithName("Article").Securable().Build();
        var invoice = new ContentTypeDefinitionBuilder().WithName("Invoice").Securable().Build();
        definitions.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync([article, invoice]);
        definitions.Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>())).ReturnsAsync((string name) => new[] { article, invoice }.FirstOrDefault(definition => definition.Name == name?.Trim()));
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.NewAsync(It.IsAny<string>())).ReturnsAsync((string type) => new ContentItem { ContentType = type });
        using var services = AgentToolTestContext.CreateServices(authorize: (permission, resource) => (resource as ContentItem)?.ContentType == "Article" || permission.Name.EndsWith("_Article", StringComparison.Ordinal))
            .AddSingleton(definitions.Object)
            .AddSingleton(contentManager.Object)
            .BuildServiceProvider();

        // Act
        var asText = await AIToolAccessTestServices.DecideAsync(GetContentItemSchemaTool.TheName, services, new() { ["contentTypes"] = contentType });
        var asList = await AIToolAccessTestServices.DecideAsync(GetContentItemSchemaTool.TheName, services, new() { ["contentTypes"] = JsonSerializer.SerializeToElement(new[] { contentType }) });
        var asJsonText = await AIToolAccessTestServices.DecideAsync(GetContentItemSchemaTool.TheName, services, new() { ["contentTypes"] = JsonSerializer.SerializeToElement(contentType) });

        // Assert
        Assert.Equal(expected, asText.IsAllowed);
        Assert.Equal(expected, asList.IsAllowed);
        Assert.Equal(expected, asJsonText.IsAllowed);
    }

    private static Dictionary<string, object> MediaArguments(string argument, string value)
    {
        return argument switch
        {
            "paths" => new() { [argument] = value.Split('|') },
            "files" => new() { [argument] = JsonNode.Parse($$"""[{ "path": "{{value.Split('>')[0]}}", "newPath": "{{value.Split('>')[1]}}" }]""") },
            _ => new() { [argument] = value, ["url"] = "https://example.com/logo.png" },
        };
    }

    private static ServiceProvider CreateServices(Func<Permission, bool> authorize, Action<IServiceCollection> configure = null)
    {
        var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => authorize(permission));

        configure?.Invoke(services);

        return services.BuildServiceProvider();
    }

    private sealed class NamedStubTool : Microsoft.Extensions.AI.AIFunction
    {
        protected override ValueTask<object> InvokeCoreAsync(Microsoft.Extensions.AI.AIFunctionArguments arguments, CancellationToken cancellationToken)
            => ValueTask.FromResult<object>(null);
    }
}
