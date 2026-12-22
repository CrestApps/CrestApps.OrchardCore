using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Core;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Transactions;

/// <summary>
/// A money operation that failed is saved as an open payment issue, and a failure to save it never interrupts the code
/// that is already handling the first failure.
/// </summary>
public sealed class PaymentIssueRecorderTests
{
    private static readonly DateTime _now = new(2026, 11, 3, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task RecordAsync_SavesTheIssueAsOpen_WithItsIdAndTime()
    {
        var saved = new List<PaymentIssue>();
        var store = new Mock<IPaymentIssueStore>();
        store.Setup(value => value.CreateAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback((PaymentIssue issue, CancellationToken _) => saved.Add(issue))
            .Returns(ValueTask.CompletedTask);

        var recorder = CreateRecorder(store.Object);

        Assert.True(await recorder.RecordAsync(new PaymentIssue { Kind = PaymentIssueKinds.RefundFailed, Status = PaymentIssueStatus.Resolved }, TestContext.Current.CancellationToken));

        var issue = Assert.Single(saved);

        Assert.Equal(PaymentIssueStatus.Open, issue.Status);
        Assert.Equal(26, issue.ItemId.Length);
        Assert.Equal(_now, issue.CreatedUtc);
    }

    [Fact]
    public async Task RecordAsync_WhenTheStoreFails_ReturnsFalseInsteadOfThrowing()
    {
        var store = new Mock<IPaymentIssueStore>();
        store.Setup(value => value.CreateAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("The database is down."));

        var recorder = CreateRecorder(store.Object);

        Assert.False(await recorder.RecordAsync(new PaymentIssue { Kind = PaymentIssueKinds.RefundFailed }, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RecordAsync_WhenTheStoreFails_LogsTheIssueValuesWithoutTheirLineBreaks()
    {
        // Arrange
        var store = new Mock<IPaymentIssueStore>();
        store.Setup(value => value.CreateAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("The database is down."));

        var logger = new RecordingLogger<PaymentIssueRecorderTests>();
        var recorder = CreateRecorder(store.Object, logger);
        var issue = new PaymentIssue
        {
            Kind = PaymentIssueKinds.RefundFailed,
            ReferenceType = "Order",
            ReferenceId = "order-1\r\nforged-reference",
            Message = "The refund failed.\r\nERROR forged log line",
        };

        // Act
        await recorder.RecordAsync(issue, TestContext.Current.CancellationToken);

        // Assert
        var entry = Assert.Single(logger.Entries);

        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.DoesNotContain('\r', entry.Message);
        Assert.DoesNotContain('\n', entry.Message);
        Assert.Contains("forged log line", entry.Message, StringComparison.Ordinal);
    }

    private static IPaymentIssueRecorder CreateRecorder(IPaymentIssueStore store, ILogger logger = null)
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        ILoggerFactory loggerFactory = logger is null
            ? NullLoggerFactory.Instance
            : new LoggerFactory([new SingleLoggerProvider(logger)]);

        var services = new ServiceCollection()
            .AddSingleton(store)
            .AddSingleton(clock.Object)
            .AddSingleton(loggerFactory)
            .AddSingleton(typeof(ILogger<>), typeof(Logger<>))
            .AddPaymentIssues();

        return services.BuildServiceProvider().GetRequiredService<IPaymentIssueRecorder>();
    }

    private sealed class SingleLoggerProvider : ILoggerProvider
    {
        private readonly ILogger _logger;

        public SingleLoggerProvider(ILogger logger)
        {
            _logger = logger;
        }

        public ILogger CreateLogger(string categoryName)
            => _logger;

        public void Dispose()
        {
        }
    }
}
