using System.Security.Claims;
using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Indexes;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Indexes;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.ContactCenter.SharedSkills;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.Core.Indexes;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Tests.Skills;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.Security;
using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

/// <summary>
/// Contact Center on the shared skill catalog: its skills live only in the Skills catalog, with the ids they had, and an
/// agent's routing proficiencies and the user's shared skills stay in step both ways. Contact
/// Center names skills by their name, the catalog by id.
/// </summary>
public sealed class SharedSkillsTests
{
    [Theory]
    [InlineData("ManageSkills", true, true)]
    [InlineData("AssignSkills", true, true)]
    [InlineData("ManageSkills", false, false)]
    [InlineData("ManageCertifications", true, false)]
    public async Task ManagingContactCenterSkills_LetsAUserManageAndAssignTheSharedSkills(string permission, bool managesContactCenterSkills, bool expected)
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "manager")], "test"));
        var authorization = new Mock<IAuthorizationService>();

        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Failed());
        authorization
            .Setup(service => service.AuthorizeAsync(user, null, It.Is<IEnumerable<IAuthorizationRequirement>>(requirements => requirements.OfType<PermissionRequirement>().Any(requirement => requirement.Permission.Name == ContactCenterPermissions.ManageSkills.Name))))
            .ReturnsAsync(managesContactCenterSkills ? AuthorizationResult.Success() : AuthorizationResult.Failed());

        var shared = permission switch
        {
            "ManageSkills" => SkillsPermissions.ManageSkills,
            "AssignSkills" => SkillsPermissions.AssignSkills,
            _ => new global::OrchardCore.Security.Permissions.Permission(permission),
        };
        var requirement = new PermissionRequirement(shared);
        var context = new AuthorizationHandlerContext([requirement], user, null);
        var handler = new ContactCenterSkillsAuthorizationHandler(new Lazy<IAuthorizationService>(() => authorization.Object));

        // Act
        await handler.HandleAsync(context);

        // Assert
        Assert.Equal(expected, context.HasSucceeded);
    }

    private const string AgentUserId = "agent-user";

    [Fact]
    public async Task ContactCenterReads_ComeFromTheSharedCatalog_AndSkillsMissingThereAreCopiedWithTheirIds()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var existing = await harness.RunAsync(async services =>
        {
            var skill = new ContactCenterSkill { Name = "Spanish", Enabled = true };

            await services.GetRequiredService<ContactCenterSkillStore>().CreateAsync(skill);

            return skill;
        });

        // Act
        var enabled = await harness.RunAsync(services => services.GetRequiredService<IContactCenterSkillManager>().GetEnabledAsync());
        var shared = await harness.RunAsync(services => services.GetRequiredService<ISkillManager>().FindByIdAsync(existing.ItemId).AsTask(), commit: false);

        // Assert
        Assert.Equal([existing.ItemId], enabled.Select(skill => skill.ItemId));
        Assert.NotNull(shared);
        Assert.Equal("Spanish", shared.Name);
    }

    [Fact]
    public async Task ASkillCreatedInContactCenter_IsInTheSharedCatalog_AndNotCopiedToTheOldStore()
    {
        // Arrange
        await using var harness = await CreateAsync();

        // Act
        var created = await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IContactCenterSkillManager>();
            var skill = await manager.NewAsync();

            skill.Name = "French";
            await manager.CreateAsync(skill);

            return skill;
        });
        var shared = await harness.RunAsync(services => services.GetRequiredService<ISkillManager>().FindByNameAsync("French"), commit: false);
        var copy = await harness.RunAsync(services => services.GetRequiredService<ContactCenterSkillStore>().FindByIdAsync(created.ItemId).AsTask(), commit: false);

        // Assert
        Assert.Equal(created.ItemId, shared?.ItemId);
        Assert.Null(copy);
    }

    [Fact]
    public async Task ASkillAddedToTheSkillsCatalog_IsSeenByContactCenter_WithoutACopy()
    {
        // Arrange
        await using var harness = await CreateAsync();

        // Act
        var skill = await harness.AddSkillAsync("Billing");
        var seen = await harness.RunAsync(services => services.GetRequiredService<IContactCenterSkillManager>().FindByNameAsync("Billing"), commit: false);
        var copy = await harness.RunAsync(services => services.GetRequiredService<ContactCenterSkillStore>().FindByIdAsync(skill.ItemId).AsTask(), commit: false);

        // Assert
        Assert.Equal(skill.ItemId, seen?.ItemId);
        Assert.Null(copy);
    }

    [Fact]
    public async Task SavingAnAgentsProficiencies_GivesTheUserTheSharedSkills()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var spanish = await harness.AddSkillAsync("Spanish");

        // Act
        await SaveAgentAsync(harness, new AgentSkill { SkillId = "spanish", Proficiency = 4 }, new AgentSkill { SkillId = "Not in the catalog", Proficiency = 2 });
        var assignments = await GetAssignmentsAsync(harness);

        // Assert (the name matches whatever its case; a tag with no catalog skill stays only in Contact Center)
        var assignment = Assert.Single(assignments);
        Assert.Equal(spanish.ItemId, assignment.SkillId);
        Assert.Equal(4, assignment.Proficiency);
    }

    [Fact]
    public async Task GivingTheUserASkillInTheSkillsCatalog_UpdatesTheAgentsProficiencies_AndKeepsTheirOtherTags()
    {
        // Arrange
        await using var harness = await CreateAsync();
        await harness.AddSkillAsync("Spanish");
        var billing = await harness.AddSkillAsync("Billing");

        await SaveAgentAsync(harness, new AgentSkill { SkillId = "Spanish", Proficiency = 4 }, new AgentSkill { SkillId = "Legacy tag", Proficiency = 2 });

        // Act
        await SkillsTests.AssignAsync(harness, SkillSubject.User(AgentUserId), billing.ItemId, 5);
        var profile = await GetAgentAsync(harness);

        // Assert
        Assert.Equal(
            new[] { ("Billing", 5), ("Legacy tag", 2), ("Spanish", 4) },
            profile.SkillProficiencies.Select(skill => (skill.SkillId, skill.Proficiency)).OrderBy(skill => skill.SkillId, StringComparer.Ordinal));
    }

    [Fact]
    public async Task TakingASkillAwayInTheSkillsCatalog_RemovesItFromTheAgent()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var spanish = await harness.AddSkillAsync("Spanish");

        await SaveAgentAsync(harness, new AgentSkill { SkillId = "Spanish", Proficiency = 4 });

        // Act
        await harness.RunAsync(services => services.GetRequiredService<ISkillAssignmentService>().RemoveAsync(SkillSubject.User(AgentUserId), spanish.ItemId, "tester"));
        var profile = await GetAgentAsync(harness);

        // Assert
        Assert.Empty(profile.SkillProficiencies);
    }

    [Fact]
    public async Task SavingAnAgentWithoutSkillChanges_LeavesTheSharedAssignmentsAlone()
    {
        // Arrange
        var handler = new SkillsTests.RecordingAssignmentHandler();
        await using var harness = await CreateAsync(services => services.AddSingleton<ISkillAssignmentHandler>(handler));
        await harness.AddSkillAsync("Spanish");

        await SaveAgentAsync(harness, new AgentSkill { SkillId = "Spanish", Proficiency = 4 });
        handler.Contexts.Clear();

        // Act (a presence change saves the profile again with the same skills)
        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgentProfileManager>();
            var profile = await manager.FindByUserIdAsync(AgentUserId);

            profile.PresenceStatus = AgentPresenceStatus.Available;
            await manager.UpdateAsync(profile);
        });

        // Assert
        Assert.Empty(handler.Contexts);
    }

    [Fact]
    public async Task Backfill_PushesAgentsSavedBeforeTheCatalogWasShared_Once()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var spanish = await harness.AddSkillAsync("Spanish");

        // A profile written straight to the store, as one saved before Skills was turned on.
        await harness.RunAsync(services => services.GetRequiredService<IAgentProfileStore>().CreateAsync(new AgentProfile
        {
            Name = "agent",
            UserId = AgentUserId,
            SkillProficiencies = [new AgentSkill { SkillId = "Spanish", Proficiency = 3 }],
        }).AsTask());

        // Act
        var first = await harness.RunAsync(services => services.GetRequiredService<SharedAgentSkillsBackfill>().RunAsync(100));
        var second = await harness.RunAsync(services => services.GetRequiredService<SharedAgentSkillsBackfill>().RunAsync(100));
        var assignments = await GetAssignmentsAsync(harness);

        // Assert
        Assert.Equal(1, first);
        Assert.Equal(0, second);
        Assert.Equal(spanish.ItemId, Assert.Single(assignments).SkillId);
    }

    [Fact]
    public async Task Backfill_AnAgentThatFails_LosesNothingOfTheOthers()
    {
        // Arrange: the catalog can't be written for the second of three agents.
        var changed = new Mock<ISkillAssignmentHandler>();
        changed
            .Setup(handler => handler.AssignmentsChangedAsync(It.Is<SkillAssignmentsChangedContext>(context => context.Subject.Id == "user-2"), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConcurrencyException(new Document()));
        await using var harness = await CreateAsync(services => services.AddSingleton(changed.Object));
        await harness.AddSkillAsync("Spanish");

        foreach (var userId in new[] { "user-1", "user-2", "user-3" })
        {
            await harness.RunAsync(services => services.GetRequiredService<IAgentProfileStore>().CreateAsync(new AgentProfile
            {
                Name = userId,
                UserId = userId,
                SkillProficiencies = [new AgentSkill { SkillId = "Spanish", Proficiency = 3 }],
            }).AsTask());
        }

        var errors = new List<Exception>();

        // Act
        var pushed = await harness.RunAsync(services => services.GetRequiredService<SharedAgentSkillsBackfill>().RunAsync(100, errors.Add));

        // Assert
        Assert.Equal(2, pushed);
        Assert.Single(errors);

        foreach (var (userId, inStep) in new[] { ("user-1", true), ("user-2", false), ("user-3", true) })
        {
            var agent = await harness.RunAsync(services => services.GetRequiredService<IAgentProfileManager>().FindByUserIdAsync(userId));

            Assert.Equal(inStep, AgentSkillsSync.IsInStep(agent));
        }
    }

    [Fact]
    public async Task Backfill_PushesASyncedAgent_WhoseLaterChangesWereNotSynced()
    {
        // Arrange
        await using var harness = await CreateAsync(pending: new PendingAgentSkillsSyncs());
        var spanish = await harness.AddSkillAsync("Spanish");
        await harness.AddSkillAsync("French");
        await SaveAgentAsync(harness, new AgentSkill { SkillId = "Spanish", Proficiency = 3 }, new AgentSkill { SkillId = "French", Proficiency = 3 });

        // The save is kept but its sync never runs, as when it failed.
        await SaveAgentProfileAsync(harness, new AgentSkill { SkillId = "Spanish", Proficiency = 5 });

        // Act
        var first = await harness.RunAsync(services => services.GetRequiredService<SharedAgentSkillsBackfill>().RunAsync(100));
        var second = await harness.RunAsync(services => services.GetRequiredService<SharedAgentSkillsBackfill>().RunAsync(100));

        // Assert
        var assignment = Assert.Single(await GetAssignmentsAsync(harness));
        Assert.Equal(1, first);
        Assert.Equal(0, second);
        Assert.Equal(spanish.ItemId, assignment.SkillId);
        Assert.Equal(5, assignment.Proficiency);
    }

    [Fact]
    public async Task SavingAnAgent_WhenTheSkillsTablesAreMissing_KeepsTheAgentsChanges()
    {
        // Arrange
        var pending = new PendingAgentSkillsSyncs();
        await using var harness = await CreateAsync(pending: pending);
        await harness.AddSkillAsync("Spanish");
        await SaveAgentAsync(harness, new AgentSkill { SkillId = "Spanish", Proficiency = 4 });

        // A Skills migration that timed out at startup leaves the catalog's tables missing.
        await DropSkillIndexTableAsync(harness);

        // Act (a supervisor frees the agent, and their skills changed since the last sync)
        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgentProfileManager>();
            var profile = await manager.FindByUserIdAsync(AgentUserId);

            profile.PresenceStatus = AgentPresenceStatus.Available;
            profile.SkillProficiencies = [new AgentSkill { SkillId = "Spanish", Proficiency = 2 }];
            await manager.UpdateAsync(profile);
        });
        var saved = await GetAgentAsync(harness);

        // Assert (the save is committed and the sync waits for later; a sync run inside the save cancelled the whole
        // session, so the state change was silently thrown away)
        Assert.Equal(AgentPresenceStatus.Available, saved.PresenceStatus);
        Assert.Equal(2, Assert.Single(saved.SkillProficiencies).Proficiency);
        Assert.Equal([saved.ItemId], pending.AgentIds);
    }

    [Fact]
    public async Task SavingAnAgent_RunsTheSyncAfterTheSave_OncePerScope()
    {
        // Arrange
        var pending = new PendingAgentSkillsSyncs();
        await using var harness = await CreateAsync(pending: pending);
        await harness.AddSkillAsync("Spanish");

        // Act (one request saves the same agent twice)
        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgentProfileManager>();
            var profile = await manager.NewAsync();

            profile.Name = "agent";
            profile.UserId = AgentUserId;
            profile.SkillProficiencies = [new AgentSkill { SkillId = "Spanish", Proficiency = 4 }];
            await manager.CreateAsync(profile);

            profile.PresenceStatus = AgentPresenceStatus.Available;
            await manager.UpdateAsync(profile);
        });
        var before = await GetAssignmentsAsync(harness);
        var agentIds = pending.AgentIds.ToArray();

        await pending.RunAsync(harness);
        var after = await GetAssignmentsAsync(harness);
        var synced = await GetAgentAsync(harness);

        // Assert
        Assert.Empty(before);
        Assert.Single(agentIds);
        Assert.Equal(4, Assert.Single(after).Proficiency);
        Assert.True(AgentSkillsSync.IsInStep(synced));
    }

    private static Task<SkillsTestHarness> CreateAsync(Action<IServiceCollection> configure = null, PendingAgentSkillsSyncs pending = null)
    {
        pending ??= new PendingAgentSkillsSyncs();

        return SkillsTestHarness.CreateAsync(
            services =>
            {
                services.AddScoped<IAgentProfileStore, AgentProfileStore>();
                services.AddScoped<IAgentProfileManager, AgentProfileManager>();
                services.AddScoped<IContactCenterSkillStore, ContactCenterSkillStore>();
                services.AddScoped<IContactCenterSkillManager, ContactCenterSkillManager>();
                services.AddSingleton<IContactCenterConfigurationCache, PassThroughConfigurationCache>();
                ContactCenterSharedSkills.AddCatalog(services);
                ContactCenterSharedSkills.AddAgentSync(services);
                services.AddScoped<IContactCenterScopeExecutor, ContactCenterScopeExecutor>();

                // No shell scope runs deferred tasks here, so the syncs are collected and run by the test.
                services.AddSingleton(pending);
                services.Replace(ServiceDescriptor.Scoped<IAgentSkillsSyncScheduler>(provider => new CollectingScheduler(provider.GetRequiredService<PendingAgentSkillsSyncs>())));
                configure?.Invoke(services);
            },
            CreateContactCenterSchemaAsync,
            [new AgentProfileIndexProvider(), new ContactCenterSkillIndexProvider()],
            [ContactCenterStorage.CollectionName]);
    }

    private static async Task CreateContactCenterSchemaAsync(ISchemaBuilder schemaBuilder)
    {
        await schemaBuilder.CreateMapIndexTableAsync<AgentProfileIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Name", column => column.WithLength(255))
            .Column<string>("UserId", column => column.WithLength(26))
            .Column<string>("PresenceStatus", column => column.WithLength(50)),
            collection: ContactCenterStorage.CollectionName);

        await schemaBuilder.CreateMapIndexTableAsync<ContactCenterSkillIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Name", column => column.WithLength(255))
            .Column<bool>("Enabled"),
            collection: ContactCenterStorage.CollectionName);
    }

    private static async Task DropSkillIndexTableAsync(SkillsTestHarness harness)
    {
        await using var connection = harness.Store.Configuration.ConnectionFactory.CreateConnection();
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = $"DROP TABLE \"{SkillsConstants.CollectionName}_{nameof(SkillIndex)}\"";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    // Saves the agent in one scope, then runs the shared skills sync the save scheduled, as the request's deferred
    // task does.
    private static async Task SaveAgentAsync(SkillsTestHarness harness, params AgentSkill[] skills)
    {
        await SaveAgentProfileAsync(harness, skills);
        await harness.Services.GetRequiredService<PendingAgentSkillsSyncs>().RunAsync(harness);
    }

    private static Task SaveAgentProfileAsync(SkillsTestHarness harness, params AgentSkill[] skills)
    {
        return harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgentProfileManager>();
            var profile = await manager.FindByUserIdAsync(AgentUserId);

            if (profile is null)
            {
                profile = await manager.NewAsync();
                profile.Name = "agent";
                profile.UserId = AgentUserId;
                profile.SkillProficiencies = skills.ToList();
                await manager.CreateAsync(profile);

                return;
            }

            profile.SkillProficiencies = skills.ToList();
            await manager.UpdateAsync(profile);
        });
    }

    private static Task<AgentProfile> GetAgentAsync(SkillsTestHarness harness)
    {
        return harness.RunAsync(services => services.GetRequiredService<IAgentProfileManager>().FindByUserIdAsync(AgentUserId), commit: false);
    }

    private static Task<IReadOnlyList<SkillAssignment>> GetAssignmentsAsync(SkillsTestHarness harness)
    {
        return harness.RunAsync(services => services.GetRequiredService<ISkillAssignmentService>().GetAssignmentsAsync(SkillSubject.User(AgentUserId)), commit: false);
    }

    private sealed class PendingAgentSkillsSyncs
    {
        private readonly List<string> _agentIds = [];

        public IReadOnlyList<string> AgentIds => _agentIds;

        public void Add(string agentId) => _agentIds.Add(agentId);

        public async Task RunAsync(SkillsTestHarness harness)
        {
            var agentIds = _agentIds.ToArray();

            _agentIds.Clear();

            foreach (var agentId in agentIds)
            {
                await harness.RunAsync(services => services.GetRequiredService<AgentSkillsSyncRunner>().RunAsync(agentId, TestContext.Current.CancellationToken));
            }
        }
    }

    private sealed class CollectingScheduler : IAgentSkillsSyncScheduler
    {
        private readonly PendingAgentSkillsSyncs _pending;
        private readonly HashSet<string> _scheduled = new(StringComparer.Ordinal);

        public CollectingScheduler(PendingAgentSkillsSyncs pending)
        {
            _pending = pending;
        }

        public void Schedule(string agentId)
        {
            if (_scheduled.Add(agentId))
            {
                _pending.Add(agentId);
            }
        }
    }

    private sealed class PassThroughConfigurationCache : IContactCenterConfigurationCache
    {
        public Task<IReadOnlyCollection<T>> GetEnabledAsync<T>(Func<CancellationToken, Task<IReadOnlyCollection<T>>> factory, CancellationToken cancellationToken = default)
            => factory(cancellationToken);

        public Task InvalidateEnabledAsync<T>() => Task.CompletedTask;
    }
}
