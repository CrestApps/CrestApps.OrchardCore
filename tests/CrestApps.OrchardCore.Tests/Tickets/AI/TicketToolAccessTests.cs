using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.AI;
using CrestApps.OrchardCore.Tickets.AI.Access;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Tickets.AI;

/// <summary>
/// Who may call the ticket tools. Ticket permissions are granted desk by desk, so each call is checked on the ticket or the
/// desk it names, with the same rules as the ticket pages.
/// </summary>
public sealed class TicketToolAccessTests
{
    private static readonly TicketDesk _support = new() { ItemId = "support", Name = "Support" };

    private static readonly TicketDesk _hr = new() { ItemId = "hr", Name = "HR" };

    /// <summary>
    /// The tool, the arguments after the ticket as name=value, and the operation it needs besides viewing the ticket.
    /// </summary>
    public static TheoryData<string, string, TicketOperation?> TicketTools => new()
    {
        { GetTicketTool.TheName, null, null },
        { AddTicketReplyTool.TheName, null, TicketOperation.Reply },
        { AddTicketReplyTool.TheName, "internal=true", TicketOperation.Note },
        { UpdateTicketTool.TheName, "statusId=open", TicketOperation.Edit },
        { UpdateTicketTool.TheName, "priorityId=high", TicketOperation.Edit },
        { UpdateTicketTool.TheName, "categoryId=laptops", TicketOperation.Edit },
        { UpdateTicketTool.TheName, "teamId=tier-1", TicketOperation.Assign },
        { UpdateTicketTool.TheName, "assigneeId= ", TicketOperation.Assign },
    };

    [Theory]
    [MemberData(nameof(TicketTools))]
    public async Task ATicket_NeedsThePermissionOfTheOperation_OnItsDesk(string toolName, string argument, TicketOperation? operation)
    {
        // Arrange
        string[] held = operation is null ? [Name(TicketOperation.ViewAll, _support)] : [Name(TicketOperation.ViewAll, _support), Name(operation.Value, _support)];
        var support = Arguments(argument);
        var hr = Arguments(argument);
        hr["ticket"] = "t-hr";

        // Act
        var allowed = await DecideAsync(toolName, support, held);
        var viewOnly = await DecideAsync(toolName, support, held[0]);
        var otherDesk = await DecideAsync(toolName, hr, held);
        var withoutView = await DecideAsync(toolName, support, [.. held.Skip(1), "SomethingElse"]);

        // Assert
        Assert.True(allowed.IsAllowed);
        Assert.Equal(operation is null, viewOnly.IsAllowed);
        Assert.False(otherDesk.IsAllowed);
        Assert.False(withoutView.IsAllowed);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("\"true\"", true)]
    [InlineData("false", false)]
    [InlineData("null", false)]
    // The tool adds nothing for a value it can't read, and its answer says why.
    [InlineData("\"yes\"", true)]
    public async Task AUserWhoMayOnlyAddNotes_AddsANote_ButSendsNoReply_WithTheArgumentsAsAModelSendsThem(string isInternal, bool expected)
    {
        // Arrange
        var arguments = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>($$"""{"ticket":"t-support","body":"Hello","internal":{{isInternal}}}""")
            .ToDictionary(argument => argument.Key, argument => (object)argument.Value);

        // Act
        var decision = await DecideAsync(AddTicketReplyTool.TheName, arguments, Name(TicketOperation.ViewAll, _support), Name(TicketOperation.Note, _support));

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Fact]
    public async Task AReplyThatChangesTheStatus_NeedsToEditTheTicketToo()
    {
        // Arrange
        string[] held = [Name(TicketOperation.ViewAll, _support), Name(TicketOperation.Reply, _support)];
        var arguments = Arguments("setStatusId=solved");

        // Act & Assert
        Assert.False((await DecideAsync(AddTicketReplyTool.TheName, arguments, held)).IsAllowed);
        Assert.True((await DecideAsync(AddTicketReplyTool.TheName, arguments, [.. held, Name(TicketOperation.Edit, _support)])).IsAllowed);
    }

    [Fact]
    public async Task AnAssignmentAndAnEditAtOnce_NeedBothPermissions()
    {
        // Arrange
        string[] held = [Name(TicketOperation.ViewAll, _support), Name(TicketOperation.Edit, _support)];
        var arguments = Arguments("statusId=open");
        arguments["teamId"] = "tier-1";

        // Act & Assert
        Assert.False((await DecideAsync(UpdateTicketTool.TheName, arguments, held)).IsAllowed);
        Assert.True((await DecideAsync(UpdateTicketTool.TheName, arguments, [.. held, Name(TicketOperation.Assign, _support)])).IsAllowed);
    }

    [Fact]
    public async Task ATicketThatDoesNotExist_AndOneOfAnotherDesk_GetTheSameAnswer()
    {
        // Arrange
        var held = Name(TicketOperation.ViewAll, _support);

        // Act
        var byNumber = await DecideAsync(GetTicketTool.TheName, new() { ["ticket"] = "1001" }, held);
        var otherDesk = await DecideAsync(GetTicketTool.TheName, new() { ["ticket"] = "t-hr" }, held);
        var missing = await DecideAsync(GetTicketTool.TheName, new() { ["ticket"] = "gone" }, held);
        var unnamed = await DecideAsync(GetTicketTool.TheName, [], held);

        // Assert
        Assert.True(byNumber.IsAllowed);
        Assert.False(unnamed.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.Equal(otherDesk.Reason.Replace("t-hr", "gone", StringComparison.Ordinal), missing.Reason);
    }

    [Fact]
    public async Task OpeningATicket_NeedsToReplyOnThatDesk()
    {
        // Arrange
        var held = Name(TicketOperation.Reply, _support);

        // Act
        var allowed = await DecideAsync(CreateTicketTool.TheName, new() { ["deskId"] = "support" }, held);
        var otherDesk = await DecideAsync(CreateTicketTool.TheName, new() { ["deskId"] = "hr" }, held);
        var missing = await DecideAsync(CreateTicketTool.TheName, new() { ["deskId"] = "gone" }, held);

        // Assert
        Assert.True(allowed.IsAllowed);
        Assert.False(otherDesk.IsAllowed);
        Assert.Equal(otherDesk.Reason, missing.Reason);
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData("support", null, true)]
    [InlineData("hr", null, false)]
    [InlineData("gone", null, false)]
    [InlineData(null, "me", false)]
    [InlineData("support", "me", true)]
    [InlineData("support", "Me", true)]
    [InlineData("hr", "me", false)]
    [InlineData(null, "user-2", false)]
    public async Task SearchingTickets_IsForTheCallersOwn_OrADeskWhoseTicketsTheyMayAllView(string deskId, string assignee, bool expected)
    {
        // Arrange
        var arguments = new Dictionary<string, object> { ["deskId"] = deskId, ["assignee"] = assignee };

        // Act & Assert
        Assert.Equal(expected, (await DecideAsync(SearchTicketsTool.TheName, arguments, Name(TicketOperation.ViewAll, _support))).IsAllowed);
        Assert.True((await DecideAsync(SearchTicketsTool.TheName, arguments, "ViewAllTickets")).IsAllowed);
        Assert.False((await DecideAsync(SearchTicketsTool.TheName, arguments, "SomethingElse")).IsAllowed);
    }

    [Theory]
    [InlineData(TicketOperation.ViewAssigned, true)]
    [InlineData(TicketOperation.Reply, true)]
    [InlineData(TicketOperation.Delete, false)]
    public async Task TheDesks_AreForWhoWorksOnOne(TicketOperation operation, bool expected)
    {
        // Arrange
        using var services = CreateServices(Name(operation, _hr));
        var policy = ActivatorUtilities.CreateInstance<TicketDeskPolicy>(services);

        // Act & Assert
        Assert.Equal(expected, (await AIToolAccessTestServices.DecideAsync(ListTicketOptionsTool.TheName, services)).IsAllowed);
        Assert.Equal(expected, await policy.CanOfferAsync(new ClaimsPrincipal(new ClaimsIdentity("test"))));
    }

    [Theory]
    [InlineData(TicketOperation.ViewTeam, true)]
    [InlineData(TicketOperation.Reply, false)]
    public async Task AUserWhoMayViewTicketsOfOneDesk_MayPickTheTicketTools(TicketOperation operation, bool expected)
    {
        // Arrange
        using var services = CreateServices(Name(operation, _hr));
        var policy = ActivatorUtilities.CreateInstance<TicketPolicy>(services);

        // Act & Assert
        Assert.Equal(expected, await policy.CanOfferAsync(new ClaimsPrincipal(new ClaimsIdentity("test"))));
    }

    private static string Name(TicketOperation operation, TicketDesk desk)
        => TicketsPermissions.ForDesk(operation, desk).Name;

    private static Dictionary<string, object> Arguments(string argument)
    {
        var arguments = new Dictionary<string, object> { ["ticket"] = "t-support", ["body"] = "Hello" };

        if (argument?.Split('=') is [var name, var value])
        {
            arguments[name] = value;
        }

        return arguments;
    }

    private static async Task<AIToolAccessDecision> DecideAsync(string toolName, Dictionary<string, object> arguments, params string[] held)
    {
        using var services = CreateServices(held);

        return await AIToolAccessTestServices.DecideAsync(toolName, services, arguments);
    }

    private static ServiceProvider CreateServices(params string[] held)
    {
        var desks = new Mock<ICatalog<TicketDesk>>();
        desks.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([_support, _hr]);
        desks.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => id == _support.ItemId ? _support : id == _hr.ItemId ? _hr : null);

        var support = Ticket("t-support", _support);
        var tickets = new Mock<ITicketService>();
        tickets.Setup(value => value.GetAsync("t-support")).ReturnsAsync(support);
        tickets.Setup(value => value.FindByNumberAsync("1001")).ReturnsAsync(support);
        tickets.Setup(value => value.GetAsync("t-hr")).ReturnsAsync(Ticket("t-hr", _hr));

        var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => Holds(permission, held));
        services.AddSingleton(desks.Object);
        services.AddSingleton(tickets.Object);
        services.AddSingleton<ITicketAccessService>(provider => new DefaultTicketAccessService(provider.GetRequiredService<IAuthorizationService>(), desks.Object, provider));

        return services.BuildServiceProvider();
    }

    // A permission held, or implied by one held, as Orchard Core's role handler decides.
    private static bool Holds(Permission permission, string[] held)
        => held.Contains(permission.Name) || (permission.ImpliedBy?.Any(implied => Holds(implied, held)) ?? false);

    private static ContentItem Ticket(string id, TicketDesk desk)
    {
        var ticket = new ContentItem { ContentItemId = id, ContentType = "Ticket" };
        ticket.Apply(new TicketPart { DeskId = desk.ItemId });

        return ticket;
    }
}
