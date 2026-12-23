using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Checkout.BankDebits;
using CrestApps.OrchardCore.Checkout.BankDebits.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Tests.BankDebits;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Checkout.BankDebits;

/// <summary>
/// A refund of a bank debit sends back no more than what was collected, only once it cleared, once per request, and only to
/// the verified account it came from.
/// </summary>
public sealed class BankDebitRefundsTests
{
    private readonly BankDebitsTestContext _context = new();
    private readonly List<Disbursement> _disbursements = [];
    private readonly List<PaymentIssue> _issues = [];

    [Theory]
    [InlineData(BankDebitStatus.Created)]
    [InlineData(BankDebitStatus.Batched)]
    [InlineData(BankDebitStatus.Transmitted)]
    [InlineData(BankDebitStatus.Settling)]
    [InlineData(BankDebitStatus.Returned)]
    [InlineData(BankDebitStatus.Canceled)]
    public async Task RefundAsync_BeforeTheMoneyCleared_SendsNothing(BankDebitStatus status)
    {
        // Arrange
        var debit = await DebitAsync(status);

        // Act
        var result = await Refunds().RefundAsync(Refund(debit, 10m, "1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((RefundStatus.Failed, "not_cleared"), (result.Status, result.FailureCode));
        Assert.Empty(_disbursements);
    }

    [Fact]
    public async Task RefundAsync_InParts_NeverSendsMoreThanWasCollected()
    {
        // Arrange
        var debit = await DebitAsync(BankDebitStatus.Cleared);
        var refunds = Refunds();

        // Act
        var first = await refunds.RefundAsync(Refund(debit, 80m, "1"), TestContext.Current.CancellationToken);
        var tooMuch = await refunds.RefundAsync(Refund(debit, 20.01m, "2"), TestContext.Current.CancellationToken);
        var rest = await refunds.RefundAsync(Refund(debit, 20m, "3"), TestContext.Current.CancellationToken);
        var more = await refunds.RefundAsync(Refund(debit, 0.01m, "4"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((RefundStatus.Pending, RefundStatus.Pending), (first.Status, rest.Status));
        Assert.Equal(("too_much", "too_much"), (tooMuch.FailureCode, more.FailureCode));
        Assert.Equal(100m, _disbursements.Sum(sent => sent.Amount));
    }

    [Fact]
    public async Task RefundAsync_AskedTwice_SendsOnce()
    {
        // Arrange
        var debit = await DebitAsync(BankDebitStatus.Cleared);
        var refunds = Refunds();

        // Act
        var first = await refunds.RefundAsync(Refund(debit, 40m, "1"), TestContext.Current.CancellationToken);
        var second = await refunds.RefundAsync(Refund(debit, 40m, "1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(first.ProviderRefundReference, second.ProviderRefundReference);
        Assert.Single(_disbursements);
    }

    [Fact]
    public async Task RefundAsync_AtTheSameTime_NeverSendsMoreThanWasCollected()
    {
        // Arrange
        var debit = await DebitAsync(BankDebitStatus.Cleared);
        var refunds = Refunds();

        // Act
        await Task.WhenAll(Enumerable.Range(1, 5).Select(index => refunds.RefundAsync(Refund(debit, 60m, index.ToString(System.Globalization.CultureInfo.InvariantCulture)), TestContext.Current.CancellationToken)));

        // Assert
        Assert.Equal(60m, _disbursements.Sum(sent => sent.Amount));
    }

    [Theory]
    [InlineData(DisbursementStatus.Canceled)]
    [InlineData(DisbursementStatus.Returned)]
    public async Task RefundAsync_AfterAnEarlierOneCameBack_CanSendThatMoneyAgain(DisbursementStatus ended)
    {
        // Arrange
        var debit = await DebitAsync(BankDebitStatus.Cleared);
        var refunds = Refunds();

        await refunds.RefundAsync(Refund(debit, 100m, "1"), TestContext.Current.CancellationToken);
        _disbursements[0].Status = ended;

        // Act
        var again = await refunds.RefundAsync(Refund(debit, 100m, "2"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(RefundStatus.Pending, again.Status);
    }

    [Fact]
    public async Task RefundAsync_ToAnAccountThatIsNoLongerVerified_SendsNothing()
    {
        // Arrange
        var debit = await DebitAsync(BankDebitStatus.Cleared);

        (await _context.Ach.Banking.Manager.FindByIdAsync(debit.BankAccountId, TestContext.Current.CancellationToken)).Status = BankAccountStatus.Failed;

        // Act
        var result = await Refunds().RefundAsync(Refund(debit, 10m, "1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("account_unusable", result.FailureCode);
        Assert.Empty(_disbursements);
    }

    [Theory]
    [InlineData(false, "account_changed")]
    [InlineData(true, null)]
    public async Task RefundAsync_AfterTheNumbersChanged_SendsNothing_UnlessTheBankCorrectedThem(bool isCorrection, string refusal)
    {
        // Arrange
        var debit = await DebitAsync(BankDebitStatus.Cleared);
        var account = await _context.Ach.Banking.Manager.FindByIdAsync(debit.BankAccountId, TestContext.Current.CancellationToken);

        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddDays(1);
        Assert.Empty(isCorrection
            ? _context.Ach.Banking.Service.ApplyCorrection(account, null, "987654321", null)
            : _context.Ach.Banking.Service.ApplyNumbers(account, null, "987654321"));
        account.Status = BankAccountStatus.Verified;

        // Act
        var result = await Refunds().RefundAsync(Refund(debit, 10m, "1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(refusal, result.FailureCode);
        Assert.Equal(isCorrection ? 1 : 0, _disbursements.Count);
    }

    [Fact]
    public async Task RefundAsync_ToANumberFromACorrectionImportedByHand_SendsNothing()
    {
        // Arrange
        var debit = await DebitAsync(BankDebitStatus.Cleared);

        (await _context.Ach.Banking.Manager.FindByIdAsync(debit.BankAccountId, TestContext.Current.CancellationToken)).NeedsCheckBeforePayout = true;

        // Act
        var result = await Refunds().RefundAsync(Refund(debit, 10m, "1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("account_unusable", result.FailureCode);
        Assert.Empty(_disbursements);
    }

    [Fact]
    public async Task RefundAsync_WhileAReturnOfTheDebitWaitsForAPerson_SendsNothing()
    {
        // Arrange
        var debit = await DebitAsync(BankDebitStatus.Cleared);

        await _context.Ach.Items.CreateAsync(new AchReturnItem
        {
            ItemId = "return-1",
            Kind = AchReturnItemKind.Return,
            Status = AchReturnItemStatus.NeedsReview,
            TraceNumber = debit.Current.TraceNumber,
            Code = "R10",
            LineIsDebit = true,
            ReceivedUtc = _context.Ach.Banking.Now.AddDays(3),
        }, TestContext.Current.CancellationToken);

        // Act
        var result = await Refunds().RefundAsync(Refund(debit, 10m, "1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("return_waiting", result.FailureCode);
        Assert.Empty(_disbursements);
    }

    [Fact]
    public async Task StopAsync_WhenTheBankReturnsTheDebit_StopsWhatWaitsAndNamesWhatWasSent()
    {
        // Arrange
        var debit = await DebitAsync(BankDebitStatus.Cleared);
        var refunds = Refunds();

        await refunds.RefundAsync(Refund(debit, 30m, "1"), TestContext.Current.CancellationToken);
        await refunds.RefundAsync(Refund(debit, 20m, "2"), TestContext.Current.CancellationToken);
        _disbursements[0].Status = DisbursementStatus.Submitted;

        // Act
        var sent = await refunds.StopAsync(debit, TestContext.Current.CancellationToken);
        await refunds.ReportSentAsync(debit, sent, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(DisbursementStatus.Canceled, _disbursements[1].Status);
        Assert.Equal(_disbursements[0].ItemId, Assert.Single(sent).ItemId);
        Assert.Equal((PaymentIssueKinds.PaymentReturned, 30m), (Assert.Single(_issues).Kind, _issues[0].Amount));
    }

    [Theory]
    [InlineData(DisbursementStatus.Settled, 1)]
    [InlineData(DisbursementStatus.Submitted, 0)]
    public async Task ARefundThatComesBack_TellsAPerson_OnlyWhenItWasRecordedAsPaid(DisbursementStatus before, int expected)
    {
        // Arrange
        var debit = await DebitAsync(BankDebitStatus.Cleared);
        var observer = new BankDebitRefundObserver(_context.Store, Recorder(), RecipeRoundTrip.Localizer<BankDebitRefundObserver>());
        var change = new DisbursementChange
        {
            Disbursement = new Disbursement
            {
                ItemId = "refund-1",
                SourceKind = CheckoutBankDebitsConstants.RefundSourceKind,
                SourceId = debit.ItemId,
                Amount = 10m,
                Currency = "USD",
                Status = DisbursementStatus.Returned,
            },
            Kind = DisbursementChangeKind.Returned,
            PreviousStatus = before,
        };

        // Act
        await observer.OnChangedAsync(change, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, _issues.Count(issue => issue.Kind == PaymentIssueKinds.RefundFailed && issue.ReferenceId == debit.Source.Id));
    }

    private static RefundPaymentContext Refund(BankDebit debit, decimal amount, string key)
        => new() { OriginalTransactionId = debit.ItemId, OriginalProviderReference = debit.ItemId, Amount = amount, Currency = "USD", IdempotencyKey = key };

    private async Task<BankDebit> DebitAsync(BankDebitStatus status)
    {
        var account = await _context.Ach.AccountAsync("123456789");

        _context.Authorize("6789");
        Assert.True((await _context.Service.CreateAsync(BankDebitsTestContext.Request(account, amount: 100m), TestContext.Current.CancellationToken)).Succeeded);

        var debit = _context.Store.Entries.Single();

        debit.Status = status;
        debit.Current.TraceNumber = "021000020000001";
        debit.Current.BatchedUtc = _context.Ach.Banking.Now;

        return debit;
    }

    private IPaymentIssueRecorder Recorder()
    {
        var recorder = new Mock<IPaymentIssueRecorder>();

        recorder.Setup(entry => entry.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback((PaymentIssue issue, CancellationToken _) => _issues.Add(issue))
            .ReturnsAsync(true);

        return recorder.Object;
    }

    private BankDebitRefunds Refunds()
    {
        var store = new Mock<IDisbursementStore>();
        var service = new Mock<IDisbursementService>();
        var refunds = new Mock<IPaymentRefundStore>();
        var clock = new Mock<IClock>();

        clock.SetupGet(entry => entry.UtcNow).Returns(() => _context.Ach.Banking.Now);
        refunds.Setup(entry => entry.GetByOriginalTransactionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        store.Setup(entry => entry.ListBySourceAsync(CheckoutBankDebitsConstants.RefundSourceKind, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string source, CancellationToken _) => _disbursements.Where(sent => sent.SourceId == source).ToArray());
        store.Setup(entry => entry.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(_disbursements.FirstOrDefault(sent => sent.ItemId == id)));
        service.Setup(entry => entry.CreateAsync(It.IsAny<DisbursementRequest>(), It.IsAny<CancellationToken>()))
            .Returns(async (DisbursementRequest request, CancellationToken _) =>
            {
                // Lets another refund in, if anything lets it.
                await Task.Yield();

                var sent = new Disbursement
                {
                    ItemId = "refund-" + (_disbursements.Count + 1),
                    SourceKind = request.SourceKind,
                    SourceId = request.SourceId,
                    IdempotencyKey = request.IdempotencyKey,
                    Amount = request.Amount,
                    Currency = request.Currency,
                    Status = DisbursementStatus.Pending,
                };

                _disbursements.Add(sent);

                return new DisbursementResult { Disbursement = sent };
            });
        service.Setup(entry => entry.CancelAsync(It.IsAny<Disbursement>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((Disbursement sent, string _, CancellationToken _) => sent.Status = DisbursementStatus.Canceled)
            .ReturnsAsync(true);

        return new BankDebitRefunds(
            _context.Store,
            _context.Service,
            service.Object,
            store.Object,
            _context.Ach.Banking.Manager,
            _context.Ach.Profiles,
            refunds.Object,
            Mock.Of<ICheckoutRefundReconciliationService>(),
            Recorder(),
            _context.Ach.Locks,
            clock.Object,
            RecipeRoundTrip.Localizer<BankDebitRefunds>());
    }
}
