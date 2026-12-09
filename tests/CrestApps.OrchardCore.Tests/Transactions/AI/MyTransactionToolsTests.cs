using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Receipts.Models;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.AI;
using CrestApps.OrchardCore.Transactions.Core;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.Transactions.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;

namespace CrestApps.OrchardCore.Tests.Transactions.AI;

/// <summary>
/// The signed-in person's own transaction tools act only on transactions that person may see (another person's is
/// answered as not found), and the staff tools need Manage transactions: a payment's receipt is read through the customer
/// page service, and one transaction's scheduled reminders are paused through the command service.
/// </summary>
public sealed class MyTransactionToolsTests
{
    private readonly TransactionActionToolContext _context = new();

    private readonly Mock<ITransactionVisibilityService> _visibility = new();

    private readonly Mock<ITransactionCustomerPageService> _pages = new();

    private readonly Mock<ITransactionPayLinkService> _payLinks = new();

    [Fact]
    public async Task SetTransactionRemindersPaused_PausesTheReminders_WithManageTransactions()
    {
        // Arrange
        _context.Commands
            .Setup(commands => commands.SetRemindersPausedAsync("tx-1", true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TransactionCommandResult { Transaction = _context.Transaction });

        // Act
        var nobody = await TransactionActionToolContext.InvokeAsync(new SetTransactionRemindersPausedTool(), _context.Build(signedIn: false), new() { ["transactionId"] = "tx-1", ["paused"] = true });
        var denied = await TransactionActionToolContext.InvokeAsync(new SetTransactionRemindersPausedTool(), _context.Build(authorize: (permission, _) => permission.Name != TransactionsPermissions.ManageTransactions.Name), new() { ["transactionId"] = "tx-1", ["paused"] = true });
        var answer = await TransactionActionToolContext.InvokeAsync(new SetTransactionRemindersPausedTool(), _context.Build(), new() { ["transactionId"] = "tx-1", ["paused"] = true });

        // Assert
        Assert.Equal(TransactionsAIToolBase.NotAllowedMessage, nobody);
        Assert.Equal(TransactionsAIToolBase.NotAllowedMessage, denied);
        Assert.True(JsonElement.Parse(answer).GetProperty("changed").GetBoolean());
        Assert.Contains("sent by hand still goes", answer, StringComparison.Ordinal);
        _context.Commands.Verify(commands => commands.SetRemindersPausedAsync("tx-1", true, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetPaymentReceipt_ReadsTheLatestPaymentsReceipt()
    {
        // Arrange
        SetUpReceipt();

        // Act
        var answer = await TransactionActionToolContext.InvokeAsync(new GetPaymentReceiptTool(), Build(), new() { ["transactionId"] = "tx-1" });

        // Assert
        var json = JsonElement.Parse(answer);

        Assert.Equal(("check-1", "R-0007", 40m), (json.GetProperty("paymentId").GetString(), json.GetProperty("receiptNumber").GetString(), json.GetProperty("amount").GetDecimal()));
        Assert.Equal("check", json.GetProperty("method").GetString());
    }

    [Fact]
    public async Task PayMyTransaction_GivesThePayLink_OfTheCallersOwnTransaction_Only()
    {
        // Arrange
        _payLinks.Setup(links => links.CreatePayUrlAsync(_context.Transaction, It.IsAny<CancellationToken>())).ReturnsAsync("/pay/tx-1?sig=abc");
        _visibility.Setup(visibility => visibility.CanViewAsync(_context.Transaction, AgentToolTestContext.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        // Act
        var mine = await TransactionActionToolContext.InvokeAsync(new PayMyTransactionTool(), Build(), new() { ["transaction"] = "tx-1" });

        _visibility.Setup(visibility => visibility.CanViewAsync(_context.Transaction, AgentToolTestContext.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var theirs = await TransactionActionToolContext.InvokeAsync(new PayMyTransactionTool(), Build(), new() { ["transaction"] = "tx-1" });

        // Assert
        Assert.Equal("/pay/tx-1?sig=abc", JsonElement.Parse(mine).GetProperty("payUrl").GetString());
        Assert.Equal("You have no transaction with that id. Read yours with getMyStatement.", theirs);
    }

    [Fact]
    public async Task GetMyPaymentReceipt_ReadsAReceipt_OnlyForTheCallersTransaction()
    {
        // Arrange
        SetUpReceipt();
        _visibility.Setup(visibility => visibility.CanViewAsync(_context.Transaction, AgentToolTestContext.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        // Act
        var theirs = await TransactionActionToolContext.InvokeAsync(new GetMyPaymentReceiptTool(), Build(), new() { ["transaction"] = "tx-1" });

        _visibility.Setup(visibility => visibility.CanViewAsync(_context.Transaction, AgentToolTestContext.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var mine = await TransactionActionToolContext.InvokeAsync(new GetMyPaymentReceiptTool(), Build(), new() { ["transaction"] = "tx-1" });

        // Assert
        Assert.Equal("You have no transaction with that id. Read yours with getMyStatement.", theirs);
        Assert.Equal("R-0007", JsonElement.Parse(mine).GetProperty("receiptNumber").GetString());
    }

    [Fact]
    public async Task GetMyStatement_ShowsTheCallersTransactions_WithWhatEachStillOwes()
    {
        // Arrange
        _pages
            .Setup(pages => pages.BuildStatementAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<TransactionStatementRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(TransactionCustomerPageResult<TransactionStatementViewModel>.Found(new TransactionStatementViewModel
            {
                Entries = [new TransactionStatementEntry { Transaction = _context.Transaction, PayUrl = "/pay/tx-1" }],
                TotalCount = 1,
            }));

        // Act
        var answer = await TransactionActionToolContext.InvokeAsync(new GetMyStatementTool(), Build(), new() { ["outstandingOnly"] = true });

        // Assert
        var entry = Assert.Single(JsonElement.Parse(answer).GetProperty("transactions").EnumerateArray());

        Assert.Equal(50m, entry.GetProperty("transaction").GetProperty("owed").GetDecimal());
        Assert.Equal("/pay/tx-1", entry.GetProperty("payUrl").GetString());
        _pages.Verify(pages => pages.BuildStatementAsync(It.IsAny<ClaimsPrincipal>(), It.Is<TransactionStatementRequest>(request => request.OutstandingOnly), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void TheStartup_RegistersTheFiveTools_WithoutApproval()
    {
        // Act
        var services = new ServiceCollection();
        new MyTransactionsAIToolsStartup(new PassThroughStringLocalizer<MyTransactionsAIToolsStartup>()).ConfigureServices(services);
        using var provider = services.BuildServiceProvider();
        var tools = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;

        // Assert
        Assert.Equal(5, tools.Count);
        Assert.All(tools.Values, tool =>
        {
            Assert.False(tool.RequiresApproval);
            Assert.True(tool.IsSelectable());
            Assert.Equal("Payments", tool.Category);
        });
    }

    private void SetUpReceipt()
        => _pages
            .Setup(pages => pages.BuildReceiptAsync(It.IsAny<ClaimsPrincipal>(), "tx-1", "check-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                _context.Transaction.Events[0].ReceiptNumber = "R-0007";

                return TransactionCustomerPageResult<TransactionReceiptViewModel>.Found(new TransactionReceiptViewModel
                {
                    Transaction = _context.Transaction,
                    Payment = _context.Transaction.Events[0],
                    Receipt = new ReceiptDocument { Total = 40m, Currency = "USD", Reference = "CHK-311" },
                });
            });

    private ServiceProvider Build()
    {
        var services = AgentToolTestContext.CreateServices();

        services.AddSingleton(_context.Transactions.Object);
        services.AddSingleton(_context.Commands.Object);
        services.AddSingleton(_visibility.Object);
        services.AddSingleton(_pages.Object);
        services.AddSingleton(_payLinks.Object);

        return services.BuildServiceProvider();
    }
}
