using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Transactions;

/// <summary>
/// Pins the admin actions the Transactions pages moved into <see cref="TransactionAdminActions"/>: a note added to the
/// timeline, a refund settled by hand only when it waits for manual review, and a payment issue resolved only while open.
/// </summary>
public sealed class TransactionAdminActionsTests
{
    private static readonly DateTime _now = new(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// A note is added to the end of the timeline with its author, and the transaction is marked as changed now.
    /// </summary>
    [Fact]
    public void AddNote_AddsANoteEventAndTouchesTheTransaction()
    {
        // Arrange
        var transaction = new Transaction { UpdatedUtc = _now.AddDays(-1) };
        transaction.Events.Add(new TransactionEvent { Type = TransactionEventType.Created, CreatedUtc = _now.AddDays(-1) });

        // Act
        TransactionAdminActions.AddNote(transaction, "Called the customer.", _now, "user-1", "Ada");

        // Assert
        Assert.Equal(_now, transaction.UpdatedUtc);
        Assert.Equal(2, transaction.Events.Count);
        var note = transaction.Events[1];
        Assert.Equal(TransactionEventType.Note, note.Type);
        Assert.Equal("Called the customer.", note.Message);
        Assert.Equal(_now, note.CreatedUtc);
        Assert.Equal(("user-1", "Ada"), (note.ActorId, note.ActorName));
    }

    /// <summary>
    /// A refund that waits for manual review is settled now with the trimmed reference, saved, and reported to every
    /// refund handler.
    /// </summary>
    [Fact]
    public async Task SettleRefundByHandAsync_PendingManualReview_SettlesSavesAndReports()
    {
        // Arrange
        var store = new Mock<IPaymentRefundStore>();
        var handler = new Mock<IPaymentRefundHandler>();
        await using var services = Services(handler.Object);
        var refund = new PaymentRefund { ItemId = "refund-1", Status = RefundStatus.PendingManualReview, ProviderRefundReference = "gateway-ref" };

        // Act
        var settled = await TransactionAdminActions.SettleRefundByHandAsync(services, store.Object, refund, " bank-transfer-77 ", _now, NullLogger.Instance, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(settled);
        Assert.Equal(RefundStatus.Succeeded, refund.Status);
        Assert.Equal(_now, refund.CompletedUtc);
        Assert.Equal("bank-transfer-77", refund.ProviderRefundReference);
        store.Verify(value => value.UpdateAsync(refund, It.IsAny<CancellationToken>()), Times.Once);
        handler.Verify(value => value.RefundSucceededAsync(refund, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Without a reference, the stored one is kept.
    /// </summary>
    [Fact]
    public async Task SettleRefundByHandAsync_WithoutAReference_KeepsTheStoredOne()
    {
        // Arrange
        await using var services = Services();
        var refund = new PaymentRefund { ItemId = "refund-1", Status = RefundStatus.PendingManualReview, ProviderRefundReference = "gateway-ref" };

        // Act
        await TransactionAdminActions.SettleRefundByHandAsync(services, new Mock<IPaymentRefundStore>().Object, refund, "  ", _now, NullLogger.Instance, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("gateway-ref", refund.ProviderRefundReference);
    }

    /// <summary>
    /// Any other refund is refused: nothing about it changes, it is not saved, and no handler hears of it.
    /// </summary>
    [Theory]
    [InlineData(RefundStatus.Requested)]
    [InlineData(RefundStatus.Pending)]
    [InlineData(RefundStatus.Succeeded)]
    [InlineData(RefundStatus.Failed)]
    [InlineData(RefundStatus.Canceled)]
    public async Task SettleRefundByHandAsync_OtherStatus_IsRefusedAndNothingIsSaved(RefundStatus status)
    {
        // Arrange
        var store = new Mock<IPaymentRefundStore>();
        var handler = new Mock<IPaymentRefundHandler>();
        await using var services = Services(handler.Object);
        var refund = new PaymentRefund { ItemId = "refund-1", Status = status, ProviderRefundReference = "gateway-ref" };

        // Act
        var settled = await TransactionAdminActions.SettleRefundByHandAsync(services, store.Object, refund, "bank-transfer-77", _now, NullLogger.Instance, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(settled);
        Assert.Equal(status, refund.Status);
        Assert.Null(refund.CompletedUtc);
        Assert.Equal("gateway-ref", refund.ProviderRefundReference);
        store.Verify(value => value.UpdateAsync(It.IsAny<PaymentRefund>(), It.IsAny<CancellationToken>()), Times.Never);
        handler.Verify(value => value.RefundSucceededAsync(It.IsAny<PaymentRefund>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// An open issue is resolved now by the user, with the trimmed note, and saved; a blank note is stored as none.
    /// </summary>
    [Fact]
    public async Task ResolveIssueAsync_Open_ResolvesAndSaves()
    {
        // Arrange
        var store = new Mock<IPaymentIssueStore>();
        var withNote = new PaymentIssue { ItemId = "issue-1", Status = PaymentIssueStatus.Open };
        var withoutNote = new PaymentIssue { ItemId = "issue-2", Status = PaymentIssueStatus.Open };

        // Act
        var resolved = await TransactionAdminActions.ResolveIssueAsync(store.Object, withNote, "  Refunded by hand. ", "ada", _now, TestContext.Current.CancellationToken);
        await TransactionAdminActions.ResolveIssueAsync(store.Object, withoutNote, " ", "ada", _now, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(resolved);
        Assert.Equal(PaymentIssueStatus.Resolved, withNote.Status);
        Assert.Equal(_now, withNote.ResolvedUtc);
        Assert.Equal("ada", withNote.ResolvedBy);
        Assert.Equal("Refunded by hand.", withNote.ResolutionNote);
        Assert.Null(withoutNote.ResolutionNote);
        store.Verify(value => value.UpdateAsync(withNote, It.IsAny<CancellationToken>()), Times.Once);
        store.Verify(value => value.UpdateAsync(withoutNote, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// An issue already resolved is left as it was and not saved, so the page shows no success message.
    /// </summary>
    [Fact]
    public async Task ResolveIssueAsync_AlreadyResolved_ChangesNothing()
    {
        // Arrange
        var store = new Mock<IPaymentIssueStore>();
        var issue = new PaymentIssue { ItemId = "issue-1", Status = PaymentIssueStatus.Resolved, ResolvedBy = "grace", ResolvedUtc = _now.AddDays(-1), ResolutionNote = "Done." };

        // Act
        var resolved = await TransactionAdminActions.ResolveIssueAsync(store.Object, issue, "Again", "ada", _now, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(resolved);
        Assert.Equal(("grace", _now.AddDays(-1), "Done."), (issue.ResolvedBy, issue.ResolvedUtc, issue.ResolutionNote));
        store.Verify(value => value.UpdateAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static ServiceProvider Services(params IPaymentRefundHandler[] handlers)
    {
        var services = new ServiceCollection();

        foreach (var handler in handlers)
        {
            services.AddSingleton(handler);
        }

        return services.BuildServiceProvider();
    }
}
