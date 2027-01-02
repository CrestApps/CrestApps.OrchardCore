using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Transactions.AI;
using CrestApps.OrchardCore.Transactions.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Transactions.AI;

/// <summary>
/// <c>setTransactionRemindersPaused</c> pauses and resumes the scheduled reminders of one transaction through the command
/// service, and changes nothing when they already are so or when it isn't clear what is asked.
/// </summary>
public sealed class SetTransactionRemindersPausedToolTests
{
    private readonly TransactionActionToolContext _context = new();

    [Theory]
    [InlineData(true, true)]
    [InlineData("true", true)]
    [InlineData(false, false)]
    public async Task TheReminders_ArePausedOrResumed(object paused, bool expected)
    {
        // Arrange
        _context.Transaction.RemindersPaused = !expected;
        _context.Commands.Setup(commands => commands.SetRemindersPausedAsync("tx-1", expected, It.IsAny<CancellationToken>())).ReturnsAsync(new TransactionCommandResult());

        // Act
        var answer = AgentToolTestContext.ReadJson(await TransactionActionToolContext.InvokeAsync(new SetTransactionRemindersPausedTool(), _context.Build(), new() { ["transactionId"] = "tx-1", ["paused"] = paused }));

        // Assert
        _context.Commands.Verify(commands => commands.SetRemindersPausedAsync("tx-1", expected, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal((true, expected), (answer.GetProperty("changed").GetBoolean(), answer.GetProperty("remindersPaused").GetBoolean()));
    }

    [Fact]
    public async Task NothingIsChanged_WhenTheyAreSoAlready_OrTheCallIsNotClear()
    {
        // Arrange
        _context.Transaction.RemindersPaused = true;

        // Act
        var same = AgentToolTestContext.ReadJson(await TransactionActionToolContext.InvokeAsync(new SetTransactionRemindersPausedTool(), _context.Build(), new() { ["transactionId"] = "tx-1", ["paused"] = true }));
        var unclear = await TransactionActionToolContext.InvokeAsync(new SetTransactionRemindersPausedTool(), _context.Build(), new() { ["transactionId"] = "tx-1", ["paused"] = "maybe" });
        var unknown = await TransactionActionToolContext.InvokeAsync(new SetTransactionRemindersPausedTool(), _context.Build(), new() { ["transactionId"] = "tx-9", ["paused"] = true });

        // Assert
        Assert.False(same.GetProperty("changed").GetBoolean());
        Assert.Equal("Nothing was changed: give paused as true or false.", unclear);
        Assert.Contains("no transaction has the id 'tx-9'", unknown, StringComparison.Ordinal);
        _context.Commands.VerifyNoOtherCalls();
    }
}
