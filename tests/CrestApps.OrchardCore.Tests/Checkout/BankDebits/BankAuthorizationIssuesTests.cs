using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Checkout.BankDebits;
using CrestApps.OrchardCore.Checkout.BankDebits.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Checkout.BankDebits;

/// <summary>
/// Staff hear once about an authorization that names another account than the one it is linked to.
/// </summary>
public sealed class BankAuthorizationIssuesTests
{
    private readonly Mock<IPaymentIssueStore> _store = new();
    private readonly Mock<IPaymentIssueRecorder> _recorder = new();
    private readonly List<PaymentIssue> _issues = [];

    public BankAuthorizationIssuesTests()
    {
        _store.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(_issues.FirstOrDefault(issue => issue.ItemId == id)));
        _recorder.Setup(recorder => recorder.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback((PaymentIssue issue, CancellationToken _) => _issues.Add(issue))
            .ReturnsAsync(true);
    }

    [Fact]
    public async Task ReportAsync_ForEveryTryOfThePayer_RecordsOneIssueThatNamesTheAuthorization()
    {
        // Arrange
        var issues = Issues();

        // Act
        await issues.ReportAsync(Request(), Refused(BankDebitFailure.AuthorizationMismatch), TestContext.Current.CancellationToken);
        await issues.ReportAsync(Request(), Refused(BankDebitFailure.AuthorizationMismatch), TestContext.Current.CancellationToken);

        // Assert
        var issue = Assert.Single(_issues);

        Assert.Equal(CheckoutBankDebitsConstants.AuthorizationMismatchIssueKind, issue.Kind);
        Assert.Equal("authorization-1", issue.ProviderReference);
        Assert.Contains("authorization-1", issue.Message, StringComparison.Ordinal);
        Assert.Equal("1", issue.ReferenceId);
    }

    [Fact]
    public async Task ReportAsync_AfterSomeoneClosedTheIssueWithoutACorrection_OpensItAgain()
    {
        // Arrange
        var issues = Issues();

        await issues.ReportAsync(Request(), Refused(BankDebitFailure.AuthorizationMismatch), TestContext.Current.CancellationToken);
        _issues[0].Status = PaymentIssueStatus.Resolved;

        // Act
        await issues.ReportAsync(Request(), Refused(BankDebitFailure.AuthorizationMismatch), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PaymentIssueStatus.Open, Assert.Single(_issues).Status);
        _store.Verify(store => store.UpdateAsync(_issues[0], It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ReportAsync_ForAnotherRefusal_RecordsNothing()
    {
        await Issues().ReportAsync(Request(), Refused(BankDebitFailure.AuthorizationRevoked), TestContext.Current.CancellationToken);

        Assert.Empty(_issues);
    }

    private BankAuthorizationIssues Issues()
        => new(_store.Object, _recorder.Object, RecipeRoundTrip.Localizer<BankAuthorizationIssues>());

    private static BankDebitRequest Request()
        => new() { Source = new RecordRef("Transaction", "1"), Amount = 10m, Currency = "USD" };

    private static BankDebitResult Refused(BankDebitFailure failure)
        => new() { Failure = failure, Errors = ["No."], AuthorizationId = "authorization-1" };
}
