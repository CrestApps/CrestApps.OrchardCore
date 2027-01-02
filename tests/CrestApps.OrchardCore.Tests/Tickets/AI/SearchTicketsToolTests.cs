using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets.AI;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Tickets.AI;

/// <summary>
/// The ticket search asks for what the model gave, and says so when it can't read a value instead of passing it over.
/// </summary>
public sealed class SearchTicketsToolTests
{
    [Theory]
    [InlineData("{}", 10)]
    [InlineData("""{"take":3}""", 3)]
    [InlineData("""{"take":"3"}""", 3)]
    [InlineData("""{"take":100}""", 25)]
    [InlineData("""{"take":"many"}""", 10)]
    public async Task Take_IsHowManyTicketsAreReturned(string json, int expected)
    {
        // Act
        var (asked, _) = await SearchAsync(json);

        // Assert
        Assert.Equal(expected, asked.Query.Take);
    }

    [Fact]
    public async Task TheFilters_TheSortAndThePage_AreAskedFor()
    {
        // Act
        var (asked, _) = await SearchAsync("""
            {"query":"chair wheels","status":"new, On Hold","deskId":"support","teamId":"tier-1","assignee":"Unassigned","requester":"Contact:c1","sort":"Priority","page":3,"take":5}
            """);

        // Assert
        Assert.Equal("chair wheels", asked.Query.Search);
        Assert.Equal([TicketStatusCategory.New, TicketStatusCategory.OnHold], asked.Query.Categories);
        Assert.Equal(["support"], asked.Query.DeskIds);
        Assert.Equal(["tier-1"], asked.Query.TeamIds);
        Assert.Equal(TicketAssignees.Unassigned, asked.Query.Assignee);
        Assert.Equal("Contact:c1", asked.Query.Requester);
        Assert.Equal(TicketSort.Priority, asked.Query.Sort);
        Assert.Equal(10, asked.Query.Skip);
        Assert.Null(asked.TicketIds);
    }

    [Fact]
    public async Task AnAccountAsTheRequester_IsEveryoneAtTheAccount()
    {
        // Act
        var (asked, _) = await SearchAsync("""{"requester":"Account:a1"}""");

        // Assert
        Assert.Equal("a1", asked.Query.AccountId);
        Assert.Null(asked.Query.Requester);
    }

    [Theory]
    [InlineData("""{"status":["New","Open"]}""", 2)]
    [InlineData("""{"status":"[\"New\"]"}""", 1)]
    public async Task AListOfStatuses_IsReadWhole(string json, int expected)
    {
        // Act
        var (asked, answer) = await SearchAsync(json);

        // Assert
        Assert.True(asked?.Query.Categories.Count == expected, answer);
    }

    [Theory]
    [InlineData("""{"status":"Waiting for the requester"}""", "status takes")]
    [InlineData("""{"status":["New",{"a":1}]}""", "status takes")]
    [InlineData("""{"status":["New","Done"]}""", "status takes")]
    [InlineData("""{"status":"New,Done"}""", "status takes")]
    [InlineData("""{"sort":"oldest"}""", "sort must be")]
    [InlineData("""{"requester":"Lakeline"}""", "requester")]
    [InlineData("""{"dueBefore":"1 pm"}""", "dueBefore")]
    [InlineData("""{"dueBefore":"2026-11-02T11:59"}""", "has passed already")]
    [InlineData("""{"overdue":"maybe"}""", "overdue")]
    [InlineData("""{"deskId":"gone"}""", "no desk has that id")]
    [InlineData("""{"due":"2026-11-02T13:00"}""", "'due' is not an argument")]
    public async Task AValueThatCannotBeRead_IsSaid_AndNothingIsSearched(string json, string expected)
    {
        // Act
        var (asked, answer) = await SearchAsync(json);

        // Assert
        Assert.Null(asked);
        Assert.StartsWith("Nothing was searched", answer, StringComparison.Ordinal);
        Assert.Contains(expected, answer, StringComparison.Ordinal);
    }

    private static async Task<(TicketScopedQuery Asked, string Answer)> SearchAsync(string json)
    {
        TicketScopedQuery asked = null;
        var tickets = new Mock<ITicketService>();
        tickets.Setup(service => service.ListAsync(It.IsAny<TicketScopedQuery>(), It.IsAny<CancellationToken>()))
            .Callback((TicketScopedQuery query, CancellationToken _) => asked = query)
            .ReturnsAsync(([], 0));
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(CalendarTestHarness.Now);
        await using var services = new ServiceCollection()
            .AddSingleton(tickets.Object)
            .AddSingleton(clock.Object)
            .AddSingleton<ILocalClock>(new FixedOffsetLocalClock(() => CalendarTestHarness.Now, TimeSpan.Zero))
            .AddSingleton(Catalog(new TicketDesk { ItemId = "support", Name = "Support" }))
            .AddSingleton(Catalog<TicketStatus>())
            .AddSingleton(Catalog<TicketPriority>())
            .BuildServiceProvider();
        var arguments = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json).ToDictionary(argument => argument.Key, argument => (object)argument.Value);
        var answer = await new SearchTicketsTool().InvokeAsync(new AIFunctionArguments(arguments) { Services = services }, TestContext.Current.CancellationToken);

        return (asked, answer?.ToString());
    }

    private static ICatalog<T> Catalog<T>(params T[] records)
        where T : CrestApps.Core.Models.CatalogItem
    {
        var catalog = new Mock<ICatalog<T>>();
        catalog.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(records);

        return catalog.Object;
    }
}
