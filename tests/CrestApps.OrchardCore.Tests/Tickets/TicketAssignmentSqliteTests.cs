using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Teams;
using CrestApps.OrchardCore.Teams.Core.Services;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Core.Handlers;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Deployments;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// Desk assignment on a real store with the real team assignment service and ticket load: when no one on the team is
/// available the ticket stays unassigned and its timeline says why; a source that is off by default (Contact Center
/// presence) counts only on a desk that turns it on; and a desk that honors no source assigns whoever is in the team.
/// A desk whose new tickets go to nobody stays that way in the store, a recipe and a deployment plan, and a new desk
/// starts with the least loaded member.
/// </summary>
public sealed class TicketAssignmentSqliteTests
{
    [Fact]
    public async Task WhenNoOneIsAvailable_TheTicketStaysUnassigned_AndItsTimelineSaysWhy()
    {
        // Arrange
        await using var kit = await CreateAsync(new Source("Shifts", honoredByDefault: true));

        // Act
        var created = await kit.CreateAsync();

        // Assert
        var part = (await kit.GetAsync(created.Ticket.ContentItemId)).GetOrCreate<TicketPart>();
        Assert.Null(part.AssigneeId);
        Assert.Contains(await kit.EntriesAsync(created.Ticket.ContentItemId), entry => entry.Body?.StartsWith("Not assigned: no one on the team is available now", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task ASourceOffByDefault_CountsOnlyOnADeskThatTurnsItOn()
    {
        // Arrange
        await using var byDefault = await CreateAsync(new Source("ContactCenterPresence", honoredByDefault: false));
        await using var turnedOn = await CreateAsync(new Source("ContactCenterPresence", honoredByDefault: false), desk => desk.AvailabilitySources = ["ContactCenterPresence"]);

        // Act
        var assigned = await byDefault.CreateAsync();
        var unassigned = await turnedOn.CreateAsync();

        // Assert
        Assert.Equal("ana", (await byDefault.GetAsync(assigned.Ticket.ContentItemId)).GetOrCreate<TicketPart>().AssigneeId);
        Assert.Null((await turnedOn.GetAsync(unassigned.Ticket.ContentItemId)).GetOrCreate<TicketPart>().AssigneeId);
    }

    [Fact]
    public async Task ADeskThatHonorsNoSource_AssignsWhoeverIsInTheTeam()
    {
        // Arrange
        await using var kit = await CreateAsync(new Source("Shifts", honoredByDefault: true), desk => desk.AvailabilitySources = []);

        // Act
        var created = await kit.CreateAsync();

        // Assert
        Assert.Equal("ana", (await kit.GetAsync(created.Ticket.ContentItemId)).GetOrCreate<TicketPart>().AssigneeId);
    }

    [Fact]
    public async Task ADeskChangedToNobody_StaysNobodyInTheStore_AndItsNewTicketsWaitForAnAgent()
    {
        // Arrange
        await using var kit = await CreateWithStoredDesksAsync();
        await SaveNewDeskAsync(kit, desk =>
        {
            desk.ItemId = "support";
            desk.DefaultTeamId = "t1";
            desk.AssignmentStrategy = TeamAssignmentStrategies.RoundRobin;
        });
        var before = await kit.CreateAsync();

        // Act
        await kit.RunAsync(async services =>
        {
            var desks = services.GetRequiredService<ICatalogManager<TicketDesk>>();
            var desk = await desks.FindByIdAsync("support", TestContext.Current.CancellationToken);
            desk.AssignmentStrategy = null;
            await desks.UpdateAsync(desk, cancellationToken: TestContext.Current.CancellationToken);

            return true;
        });
        var after = await kit.CreateAsync();

        // Assert
        Assert.Equal("ana", (await kit.GetAsync(before.Ticket.ContentItemId)).GetOrCreate<TicketPart>().AssigneeId);
        Assert.Null((await FindDeskAsync(kit, "Support")).AssignmentStrategy);
        var part = (await kit.GetAsync(after.Ticket.ContentItemId)).GetOrCreate<TicketPart>();
        Assert.Equal("t1", part.TeamId);
        Assert.Null(part.AssigneeId);
    }

    [Fact]
    public async Task ANewDesk_StartsWithTheLeastLoadedMember()
    {
        // Arrange
        await using var kit = await CreateWithStoredDesksAsync();

        // Act
        await SaveNewDeskAsync(kit);

        // Assert
        Assert.Equal(TeamAssignmentStrategies.LeastLoaded, (await FindDeskAsync(kit, "Support")).AssignmentStrategy);
    }

    [Theory]
    [InlineData("{}", TeamAssignmentStrategies.LeastLoaded)]
    [InlineData("{\"AssignmentStrategy\":\"RoundRobin\"}", TeamAssignmentStrategies.RoundRobin)]
    [InlineData("{\"AssignmentStrategy\":null}", null)]
    [InlineData("{\"AssignmentStrategy\":\"\"}", null)]
    public async Task ARecipeThatCreatesADesk_AssignsAsItSays_AndToTheLeastLoadedMemberWhenItSaysNothing(string values, string expected)
    {
        // Arrange
        await using var kit = await CreateWithStoredDesksAsync();

        // Act
        var errors = await ImportAsync(kit, DesksStep(values));

        // Assert
        Assert.Empty(errors);
        AssertStrategy(expected, await FindDeskAsync(kit, "Support"));
    }

    [Theory]
    [InlineData(TeamAssignmentStrategies.RoundRobin, "{}", TeamAssignmentStrategies.RoundRobin)]
    [InlineData(null, "{}", null)]
    [InlineData(TeamAssignmentStrategies.RoundRobin, "{\"AssignmentStrategy\":null}", null)]
    [InlineData(TeamAssignmentStrategies.RoundRobin, "{\"AssignmentStrategy\":\"\"}", null)]
    public async Task ARecipeThatUpdatesADesk_ChangesHowItAssignsOnlyWhenItSaysSo(string stored, string values, string expected)
    {
        // Arrange
        await using var kit = await CreateWithStoredDesksAsync();
        await SaveNewDeskAsync(kit, desk => desk.AssignmentStrategy = stored);

        // Act
        var errors = await ImportAsync(kit, DesksStep(values));

        // Assert
        Assert.Empty(errors);
        var desk = await FindDeskAsync(kit, "Support");
        Assert.Equal("From a recipe", desk.Description);
        AssertStrategy(expected, desk);
    }

    [Fact]
    public async Task ADeskOfNobody_IsStillOneOnTheSiteADeploymentPlanBringsItTo()
    {
        // Arrange
        await using var source = await CreateWithStoredDesksAsync();
        await using var target = await CreateWithStoredDesksAsync();
        await SaveNewDeskAsync(source, desk =>
        {
            desk.ItemId = UniqueId.GenerateId();
            desk.AssignmentStrategy = null;
        });

        // Act
        var step = await source.ReadAsync(services => RecipeRoundTrip.ExportAsync(
            new TicketDesksDeploymentSource(services.GetRequiredService<ICatalogManager<TicketDesk>>()),
            new TicketDesksDeploymentStep()));
        var errors = await ImportAsync(target, step);

        // Assert
        Assert.Empty(errors);
        Assert.Null((await FindDeskAsync(target, "Support")).AssignmentStrategy);

        // The recipe schema takes what a plan writes.
        var schema = await new TicketDesksRecipeStepSchema().GetSchemaAsync(TestContext.Current.CancellationToken);
        Assert.True(schema.Evaluate(JsonSerializer.SerializeToElement(step)).IsValid);
    }

    // Desks in the real store, written through their manager and handler as the Desks page, a recipe and the AI tools do.
    private static Task<TicketKit> CreateWithStoredDesksAsync()
        => CreateAsync(
            new Source("ContactCenterPresence", honoredByDefault: false),
            configureServices: services =>
            {
                services.AddScoped<ICatalog<TicketDesk>, TicketSettingsStore<TicketDesk, TicketDeskIndex>>();
                services.AddScoped<ICatalogEntryHandler<TicketDesk>, TicketSettingsRecordHandler<TicketDesk>>();
            });

    private static Task<TicketDesk> SaveNewDeskAsync(TicketKit kit, Action<TicketDesk> configure = null)
        => kit.RunAsync(async services =>
        {
            var desks = services.GetRequiredService<ICatalogManager<TicketDesk>>();
            var desk = await desks.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            desk.Name = "Support";
            configure?.Invoke(desk);
            await desks.CreateAsync(desk, TestContext.Current.CancellationToken);

            return desk;
        });

    private static Task<TicketDesk> FindDeskAsync(TicketKit kit, string name)
        => kit.ReadAsync(async services => Assert.Single(
            await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync(TestContext.Current.CancellationToken),
            desk => desk.Name == name));

    private static JsonObject DesksStep(string values)
    {
        var desk = JsonNode.Parse(values).AsObject();
        desk[nameof(TicketDesk.Name)] = "Support";
        desk[nameof(TicketDesk.Description)] = "From a recipe";

        return new JsonObject
        {
            ["name"] = TicketsConstants.RecipeSteps.Desks,
            [TicketDesksRecipeStep.EntriesName] = new JsonArray(desk),
        };
    }

    private static Task<IList<string>> ImportAsync(TicketKit kit, JsonObject step)
        => kit.RunAsync(services => RecipeRoundTrip.RunAsync(
            new TicketDesksRecipeStep(
                services.GetRequiredService<ICatalogManager<TicketDesk>>(),
                services.GetRequiredService<ICatalog<TicketDesk>>(),
                services.GetRequiredService<ICatalog<TicketPriority>>()),
            step));

    // Null and empty both leave new tickets for an agent.
    private static void AssertStrategy(string expected, TicketDesk desk)
        => Assert.Equal(expected ?? string.Empty, desk.AssignmentStrategy ?? string.Empty);

    private static Task<TicketKit> CreateAsync(Source everyoneUnavailable, Action<TicketDesk> configureDesk = null, Action<IServiceCollection> configureServices = null)
        => TicketKit.CreateAsync(
            configureDesk: desk =>
            {
                desk.DefaultTeamId = "t1";
                desk.AssignmentStrategy = TeamAssignmentStrategies.LeastLoaded;
                configureDesk?.Invoke(desk);
            },
            configureServices: services =>
            {
                services.AddScoped<ITeamAssignmentService, DefaultTeamAssignmentService>();
                services.AddSingleton<ITeamMembershipService>(new Membership());
                services.AddTeamMemberLoadSource<TicketTeamMemberLoadSource>();
                services.AddSingleton<ITeamMemberAvailabilitySource>(everyoneUnavailable);
                configureServices?.Invoke(services);
            });

    private sealed class Source : ITeamMemberAvailabilitySource
    {
        public Source(string name, bool honoredByDefault)
        {
            Name = name;
            HonoredByDefault = honoredByDefault;
        }

        public string Name { get; }

        public bool HonoredByDefault { get; }

        public Task<IReadOnlyCollection<string>> GetUnavailableAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default)
            => Task.FromResult(userIds);
    }

    private sealed class Membership : ITeamMembershipService
    {
        private static readonly IReadOnlyList<TeamMember> _members = [new TeamMember { TeamId = "t1", UserId = "ana" }];

        public Task<IReadOnlyList<TeamMember>> GetMembersAsync(string teamId, bool includeSubTeams = true, DateOnly? on = null, CancellationToken cancellationToken = default)
            => Task.FromResult(teamId == "t1" ? _members : []);

        public Task<IReadOnlyList<TeamMember>> GetMembershipsAsync(string userId, DateOnly? on = null, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<TeamMember>>([.. _members.Where(member => member.UserId == userId)]);

        public Task<bool> IsMemberAsync(string teamId, string userId, DateOnly? on = null, CancellationToken cancellationToken = default)
            => Task.FromResult(_members.Any(member => member.UserId == userId));
    }
}
