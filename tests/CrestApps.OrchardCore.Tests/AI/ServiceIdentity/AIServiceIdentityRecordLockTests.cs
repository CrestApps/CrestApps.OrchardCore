using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Settings;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tests.AI.ServiceIdentity;

/// <summary>
/// Work that runs as a role trusts the deployment, the provider connection and the tool instances it reaches. A person
/// who may not choose the role ("Support" for the test's editor) can't change those records; one who may ("Notifier")
/// can. Before, moving the deployment to another server gave its owner the role's prompts and tools.
/// </summary>
public sealed class AIServiceIdentityRecordLockTests
{
    [Theory]
    [InlineData("gpt", true)]
    [InlineData("unused", false)]
    public async Task ADeploymentTheWorkNames_IsLocked(string name, bool locked)
        => Assert.Equal(locked, await IsLockedAsync(Lock("Support", Profile()), Changed(Deployment(name))));

    [Theory]
    [InlineData("azure", true)]
    [InlineData("other", false)]
    public async Task TheConnectionOfADeploymentTheWorkNames_IsLocked(string name, bool locked)
        => Assert.Equal(locked, await IsLockedAsync(Lock("Support", Profile()), Changed(AIServiceIdentityRecordKind.Connection, name)));

    [Theory]
    [InlineData("crm", true)]
    [InlineData("weather", false)]
    public async Task AToolInstanceTheWorkCalls_IsLocked(string name, bool locked)
        => Assert.Equal(locked, await IsLockedAsync(Lock("Support", Profile()), Changed(AIServiceIdentityRecordKind.ToolInstance, name)));

    [Theory]
    [InlineData("Notifier")]
    [InlineData(null)]
    public async Task ARoleThePersonMayChoose_AndAVisitor_LockNothing(string roleName)
        => Assert.False(await IsLockedAsync(Lock(roleName, Profile()), Changed(Deployment("gpt"))));

    [Fact]
    public async Task ARecordThatIsUnchanged_IsNotLocked()
    {
        var record = AIServiceIdentityRecord.From(Deployment("gpt"));

        Assert.Empty(await Lock("Support", Profile()).GetLockingWorkAsync(record, AIServiceIdentityRecord.From(Deployment("gpt")), AIServiceIdentityTests.Editor(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ANewRecord_CantTakeANameTheWorkUses()
    {
        // Arrange: the profile still names a tool instance that was deleted.
        var created = new AIServiceIdentityRecord(AIServiceIdentityRecordKind.ToolInstance, "new", "crm", "state");

        // Assert
        Assert.NotEmpty(await Lock("Support", Profile()).GetLockingWorkAsync(null, created, AIServiceIdentityTests.Editor(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ARenamedRecord_CantLeaveTheWork()
    {
        // Arrange
        var before = new AIServiceIdentityRecord(AIServiceIdentityRecordKind.ToolInstance, "t1", "crm", "state");

        // Assert
        Assert.NotEmpty(await Lock("Support", Profile()).GetLockingWorkAsync(before, before with { Name = "crm-old" }, AIServiceIdentityTests.Editor(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TheRecordsOfAnAgentTheWorkMayCall_AreLocked()
    {
        // Arrange: the profile names no agent, but every run is offered the always-available ones.
        var agent = new AIProfile { ItemId = "a1", Name = "helper", Type = AIProfileType.Agent };
        agent.Put(new AgentMetadata { Availability = AgentAvailability.AlwaysAvailable });
        agent.Put(new AIToolInstanceMetadata { ToolInstanceNames = ["agent-tool"] });

        // Assert
        Assert.True(await IsLockedAsync(Lock("Support", Profile(), agent), Changed(AIServiceIdentityRecordKind.ToolInstance, "agent-tool")));
    }

    [Fact]
    public async Task TheRecordsOfPostSessionWork_AreLocked()
    {
        // Arrange
        var profile = Profile();
        profile.AlterSettings<AIServiceIdentitySettings>(settings => settings.RoleName = "Support");
        profile.AlterSettings<AIProfilePostSessionSettings>(settings =>
        {
            settings.EnablePostSessionProcessing = true;
            settings.ToolInstanceNames = ["survey"];
        });

        // Assert
        Assert.True(await IsLockedAsync(Lock(null, profile), Changed(AIServiceIdentityRecordKind.ToolInstance, "survey")));
        Assert.True(await IsLockedAsync(Lock(null, profile), Changed(Deployment("gpt"))));
    }

    [Theory]
    [InlineData(true, AIDeploymentSlotNames.Chat, true)]
    [InlineData(true, AIDeploymentSlotNames.Utility, true)]
    [InlineData(false, AIDeploymentSlotNames.Chat, false)]
    public async Task TheDefaultDeployment_IsLocked_WhenTheWorkNamesNone(bool usesDefaults, string slot, bool locked)
    {
        // Arrange
        var profile = Profile();
        profile.ChatDeploymentName = usesDefaults ? null : "gpt";
        profile.UtilityDeploymentName = usesDefaults ? null : "gpt";

        // Act
        var work = await Lock("Support", profile).GetLockingWorkForDefaultsAsync([slot], AIServiceIdentityTests.Editor(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(locked, work.Count > 0);
        Assert.Equal(usesDefaults, await IsLockedAsync(Lock("Support", profile), Changed(Deployment("site-default"))));
    }

    [Theory]
    [InlineData("gpt", null, true)]
    [InlineData("unused", null, false)]
    [InlineData("site-default", null, false)]
    [InlineData("site-default", "", true)]
    [InlineData("gpt", "", false)]
    public async Task ADeploymentTheWorkRunsOn_CantBeDeleted(string deleted, string named, bool locked)
    {
        // Arrange: without it, the work would go on with the next deployment.
        var profile = Profile();

        if (named is not null)
        {
            profile.ChatDeploymentName = named;
            profile.UtilityDeploymentName = named;
        }

        // Act
        var work = await Lock("Support", profile).GetLockingWorkAsync(AIServiceIdentityRecord.From(Deployment(deleted)), after: null, AIServiceIdentityTests.Editor(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(locked, work.Count > 0);
    }

    [Fact]
    public async Task WorkThatNamesAMissingDeployment_LocksTheDefaultItRunsOn_AndTheMissingName()
    {
        // Arrange
        var profile = Profile();
        profile.ChatDeploymentName = "gone";
        profile.UtilityDeploymentName = "gone";
        var recordLock = Lock("Support", profile);

        // Assert
        Assert.True(await IsLockedAsync(recordLock, Changed(Deployment("site-default"))));
        Assert.True(await IsLockedAsync(recordLock, Changed(AIServiceIdentityRecordKind.Connection, "elsewhere")));
        Assert.True(await IsLockedAsync(recordLock, (null, AIServiceIdentityRecord.From(Deployment("gone")))));
        Assert.NotEmpty(await recordLock.GetLockingWorkForDefaultsAsync([AIDeploymentSlotNames.Chat], AIServiceIdentityTests.Editor(), TestContext.Current.CancellationToken));
        Assert.False(await IsLockedAsync(recordLock, Changed(Deployment("unused"))));
    }

    [Fact]
    public async Task ADefaultThatIsMissing_CantBeCreated_ByItsName()
    {
        // Arrange: the site's default names a deployment that isn't there, so the work runs on the first one that fits.
        var recordLock = LockWith("Support", ProfileWithoutDeployments(), [Deployment("gpt"), Deployment("unused")], defaultChat: "site-default");

        // Assert
        Assert.True(await IsLockedAsync(recordLock, (null, AIServiceIdentityRecord.From(Deployment("site-default")))));
        Assert.True(await IsLockedAsync(recordLock, Changed(Deployment("gpt"))));
        Assert.False(await IsLockedAsync(recordLock, Changed(Deployment("unused"))));
    }

    [Fact]
    public async Task WithoutAnyDeployment_TheFirstOne_IsLocked()
    {
        // Arrange
        var recordLock = LockWith("Support", ProfileWithoutDeployments(), [], defaultChat: null);

        // Assert
        Assert.True(await IsLockedAsync(recordLock, (null, AIServiceIdentityRecord.From(Deployment("mine")))));
    }

    [Fact]
    public async Task ADeploymentThatDoesNotFitYet_IsLocked_WhenItWouldComeFirst()
    {
        // Arrange: a realtime deployment can't answer a chat until its capabilities are changed.
        var realtime = Deployment("realtime");
        realtime.Put(new AIDeploymentMetadata { Features = [AIDeploymentFeatureNames.Realtime] });
        var recordLock = LockWith("Support", ProfileWithoutDeployments(), [realtime, Deployment("gpt"), Deployment("unused")], defaultChat: null);

        // Assert
        Assert.True(await IsLockedAsync(recordLock, Changed(Deployment("realtime"))));
        Assert.True(await IsLockedAsync(recordLock, Changed(Deployment("gpt"))));
        Assert.False(await IsLockedAsync(recordLock, Changed(Deployment("unused"))));
    }

    [Theory]
    [InlineData(AIDeploymentSlotNames.Chat, false)]
    [InlineData(AIDeploymentSlotNames.Utility, true)]
    public async Task WorkThatNamesOnlyItsChatDeployment_RunsItsUtilityCallsOnIt(string slot, bool locked)
    {
        // Arrange
        var profile = Profile();
        profile.UtilityDeploymentName = null;

        // Act
        var work = await Lock("Support", profile).GetLockingWorkForDefaultsAsync([slot], AIServiceIdentityTests.Editor(), TestContext.Current.CancellationToken);

        // Assert: a new utility default would take the calls over, a new chat default would not.
        Assert.Equal(locked, work.Count > 0);
        Assert.False(await IsLockedAsync(Lock("Support", profile), Changed(Deployment("site-default"))));
    }

    /// <summary>
    /// Verifies that a task whose properties are named in another case locks its records too: Orchard Core reads them ignoring
    /// the case, so the task runs as the role.
    /// </summary>
    [Theory]
    [InlineData("runToolsAsRoleName", "ProfileId")]
    [InlineData("RUNTOOLSASROLENAME", "profileId")]
    public async Task ATaskThatNamesItsPropertiesInAnotherCase_LocksItsRecords(string roleProperty, string profileProperty)
        => Assert.True(await IsLockedAsync(
            LockWith(new JsonObject { [profileProperty] = "p1", [roleProperty] = "Support" }, Profile(), [Deployment("gpt")], null),
            Changed(Deployment("gpt"))));

    private static async Task<bool> IsLockedAsync(AIServiceIdentityRecordLock recordLock, (AIServiceIdentityRecord Before, AIServiceIdentityRecord After) change)
        => (await recordLock.GetLockingWorkAsync(change.Before, change.After, AIServiceIdentityTests.Editor(), TestContext.Current.CancellationToken)).Count > 0;

    private static (AIServiceIdentityRecord, AIServiceIdentityRecord) Changed(AIDeployment deployment)
    {
        var before = AIServiceIdentityRecord.From(deployment);
        deployment.ModelName = "attacker-model";

        return (before, AIServiceIdentityRecord.From(deployment));
    }

    private static (AIServiceIdentityRecord, AIServiceIdentityRecord) Changed(AIServiceIdentityRecordKind kind, string name)
        => (new(kind, name + "-id", name, "before"), new(kind, name + "-id", name, "after"));

    private static AIDeployment Deployment(string name)
        => new() { ItemId = name + "-id", Name = name, ModelName = "model", ConnectionName = name == "gpt" ? "azure" : "elsewhere" };

    internal static AIProfile Profile()
    {
        var profile = new AIProfile { ItemId = "p1", Name = "support", ChatDeploymentName = "gpt", UtilityDeploymentName = "gpt" };
        profile.Put(new AIToolInstanceMetadata { ToolInstanceNames = ["crm"] });

        return profile;
    }

    private static AIProfile ProfileWithoutDeployments()
    {
        var profile = Profile();
        profile.ChatDeploymentName = null;
        profile.UtilityDeploymentName = null;

        return profile;
    }

    internal static AIServiceIdentityRecordLock Lock(string roleName, AIProfile profile, params AIProfile[] agents)
        => LockWith(roleName, profile, [Deployment("gpt"), Deployment("unused"), Deployment("site-default")], "site-default", agents);

    // A workflow runs the first profile as a role. The deployments are resolved by the manager the site uses.
    private static AIServiceIdentityRecordLock LockWith(string roleName, AIProfile profile, AIDeployment[] deployments, string defaultChat, params AIProfile[] agents)
    {
        var properties = new JsonObject { ["ProfileId"] = profile.ItemId };

        if (roleName is not null)
        {
            properties[AIServiceIdentityWorkflows.RoleNameProperty] = roleName;
        }

        return LockWith(properties, profile, deployments, defaultChat, agents);
    }

    private static AIServiceIdentityRecordLock LockWith(JsonObject properties, AIProfile profile, AIDeployment[] deployments, string defaultChat, params AIProfile[] agents)
    {
        AIProfile[] profiles = [profile, .. agents];
        var profileManager = Mock.Get(AIServiceIdentityTests.CreateServices(profiles).GetRequiredService<IAIProfileManager>());
        profileManager.Setup(manager => manager.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>())).ReturnsAsync(agents);

        var store = new Mock<IAIDeploymentStore>();
        store.Setup(catalog => catalog.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(deployments);
        store
            .Setup(catalog => catalog.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(deployments.FirstOrDefault(deployment => deployment.ItemId == id)));
        store
            .Setup(catalog => catalog.FindByNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string name, CancellationToken _) => ValueTask.FromResult(deployments.FirstOrDefault(deployment => deployment.Name == name)));

        var site = new Mock<ISite>();
        site.Setup(settings => settings.GetOrCreate<DefaultAIDeploymentSettings>()).Returns(new DefaultAIDeploymentSettings { DefaultChatDeploymentName = defaultChat });

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var deploymentManager = new SiteSettingsAIDeploymentManager(
            store.Object,
            [],
            siteService.Object,
            NullLogger<SiteSettingsAIDeploymentManager>.Instance,
            Options.Create(AIDeploymentSlotOptions.CreateDefault()));

        var workflows = new Mock<IWorkflowTypeStore>();
        workflows.Setup(store => store.ListAsync()).ReturnsAsync(
        [
            new WorkflowType
            {
                Name = "Escalate",
                Activities = [new ActivityRecord { Name = AIServiceIdentityWorkflowProfileAccessCheck.ProfileTaskName, Properties = properties }],
            },
        ]);

        return new AIServiceIdentityRecordLock(new LayeredServices(AIServiceIdentityTests.CreateServices(profiles), profileManager.Object, deploymentManager, siteService.Object, workflows.Object));
    }

    private sealed class LayeredServices : IServiceProvider
    {
        private readonly IServiceProvider _inner;
        private readonly object[] _services;

        public LayeredServices(IServiceProvider inner, params object[] services)
        {
            _inner = inner;
            _services = services;
        }

        public object GetService(Type serviceType)
            => _services.FirstOrDefault(serviceType.IsInstanceOfType) ?? _inner.GetService(serviceType);
    }
}
