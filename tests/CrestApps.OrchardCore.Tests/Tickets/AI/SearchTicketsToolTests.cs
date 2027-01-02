using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.AI;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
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

    [Fact]
    public async Task ANameAsTheRequester_IsEveryPersonAndBusinessCalledThat()
    {
        // Act
        var (asked, _) = await SearchAsync("""{"requester":"Lakeline"}""");
        var (notAsked, answer) = await SearchAsync("""{"requester":"Nobody"}""");

        // Assert
        Assert.Equal(["Contact:c7", "Account:a7"], asked.Requesters);
        Assert.Null(asked.Query.Requester);
        Assert.Null(notAsked);
        Assert.StartsWith("No ticket was found: no person or business is called 'Nobody'.", answer, StringComparison.Ordinal);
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

    [Theory]
    [InlineData("""{"overdue":true,"sort":"priority","take":2}""", 501, "too many to put in that order")]
    [InlineData("""{"overdue":true,"take":2}""", 5000, "The ticket list of the admin shows them all")]
    [InlineData("""{"dueBefore":"2026-12-31T12:00","take":2}""", 5000, "Give an earlier dueBefore")]
    public async Task MoreTicketsThanCanBeSorted_AreListedByTheirTarget_AndThatIsSaid(string json, int count, string note)
    {
        // Act
        var (_, answer) = await SearchAsync(json, count);

        // Assert
        var result = JsonSerializer.Deserialize<JsonElement>(answer);

        Assert.Equal(count, result.GetProperty("total").GetInt32());
        Assert.Equal(["Ticket 0", "Ticket 1"], result.GetProperty("tickets").EnumerateArray().Select(ticket => ticket.GetProperty("subject").GetString()));
        Assert.Contains(note, result.GetProperty("note").GetString(), StringComparison.Ordinal);
    }

    private static async Task<(TicketScopedQuery Asked, string Answer)> SearchAsync(string json, int withTarget = 0)
    {
        // Every ticket misses its target a second after the one before it.
        var timers = Enumerable.Range(0, withTarget)
            .Select(i => new ServiceLevelTimer { ItemId = $"timer-{i}", Subject = DefaultTicketService.SubjectOf($"{i}"), Metric = "Resolution", DueUtc = CalendarTestHarness.Now.AddDays(-1).AddSeconds(i) })
            .ToArray();
        var tracker = new Mock<IServiceLevelTracker>();
        tracker.Setup(value => value.ListDueAsync(It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, DateTime? _, DateTime _, int skip, int take, CancellationToken _) => timers.Skip(skip).Take(take).ToArray());
        TicketScopedQuery asked = null;
        var tickets = new Mock<ITicketService>();
        tickets.Setup(service => service.ListAsync(It.IsAny<TicketScopedQuery>(), It.IsAny<CancellationToken>()))
            .Callback((TicketScopedQuery query, CancellationToken _) => asked = query)
            .ReturnsAsync((TicketScopedQuery query, CancellationToken _) => ([.. (query.TicketIds ?? []).Select(Ticket)], query.TicketIds?.Count ?? 0));
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(CalendarTestHarness.Now);
        var directory = new Mock<IPartyDirectory>();
        directory.SetupGet(value => value.Kinds).Returns([PartyKinds.Account, PartyKinds.Contact]);
        directory.Setup(value => value.SearchAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        directory.Setup(value => value.SearchAsync(PartyKinds.Contact, "Lakeline", It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([new PartyOption("c7", "Lakeline front desk")]);
        directory.Setup(value => value.SearchAsync(PartyKinds.Account, "Lakeline", It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([new PartyOption("a7", "Lakeline Hotels")]);
        await using var services = new ServiceCollection()
            .AddSingleton(tickets.Object)
            .AddSingleton(directory.Object)
            .AddSingleton(clock.Object)
            .AddSingleton(tracker.Object)
            .AddSingleton<ILocalClock>(new FixedOffsetLocalClock(() => CalendarTestHarness.Now, TimeSpan.Zero))
            .AddSingleton(Catalog(new TicketDesk { ItemId = "support", Name = "Support" }))
            .AddSingleton(Catalog<TicketStatus>())
            .AddSingleton(Catalog<TicketPriority>())
            .BuildServiceProvider();
        var arguments = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json).ToDictionary(argument => argument.Key, argument => (object)argument.Value);
        var answer = await new SearchTicketsTool().InvokeAsync(new AIFunctionArguments(arguments) { Services = services }, TestContext.Current.CancellationToken);

        return (asked, answer?.ToString());
    }

    private static ContentItem Ticket(string id)
    {
        var ticket = new ContentItem { ContentItemId = id, ContentType = TicketsConstants.DefaultContentType, DisplayText = $"Ticket {id}" };

        ticket.Alter<TicketPart>(part =>
        {
            part.Number = id.PadLeft(6, '0');
        });

        return ticket;
    }

    private static ICatalog<T> Catalog<T>(params T[] records)
        where T : CrestApps.Core.Models.CatalogItem
    {
        var catalog = new Mock<ICatalog<T>>();
        catalog.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(records);

        return catalog.Object;
    }
}
