using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.AI;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Tickets.AI;

/// <summary>
/// The ticket search returns as many tickets as the model asks for, within its limit.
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
        // Arrange
        TicketScopedQuery asked = null;
        var tickets = new Mock<ITicketService>();
        tickets.Setup(service => service.ListAsync(It.IsAny<TicketScopedQuery>(), It.IsAny<CancellationToken>()))
            .Callback((TicketScopedQuery query, CancellationToken _) => asked = query)
            .ReturnsAsync(([], 0));
        var desks = new Mock<ICatalog<TicketDesk>>();
        desks.Setup(catalog => catalog.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var services = new ServiceCollection().AddSingleton(tickets.Object).AddSingleton(desks.Object).BuildServiceProvider();
        var arguments = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json).ToDictionary(argument => argument.Key, argument => (object)argument.Value);

        // Act
        await new SearchTicketsTool().InvokeAsync(new AIFunctionArguments(arguments) { Services = services }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, asked.Query.Take);
    }
}
