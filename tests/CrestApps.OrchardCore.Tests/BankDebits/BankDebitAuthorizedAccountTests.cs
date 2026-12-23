using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// The account holder signed for the last digits of an account. Staff can link the authorization to another of the holder's
/// accounts by hand, and then nothing is collected from it.
/// </summary>
public sealed class BankDebitAuthorizedAccountTests
{
    [Fact]
    public async Task CreateAsync_WithTheDigitsThatWereSignedFor_MakesTheDebit()
    {
        // Arrange
        var context = new BankDebitsTestContext();
        var account = await context.Ach.AccountAsync("123456789");

        context.Authorize("6789");

        // Act
        var result = await context.Service.CreateAsync(BankDebitsTestContext.Request(account), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, string.Join(' ', result.Errors));
        Assert.Equal(BankDebitStatus.Created, Assert.Single(context.Store.Entries).Status);
    }

    [Theory]
    [InlineData("4321")]
    [InlineData(null)]
    public async Task CreateAsync_WithOtherDigitsThanTheAccount_MakesNoDebitAndNamesTheAuthorization(string signedFor)
    {
        // Arrange
        var context = new BankDebitsTestContext();
        var account = await context.Ach.AccountAsync("123456789");
        var authorization = context.Authorize(signedFor);
        var request = BankDebitsTestContext.Request(account);

        // Act
        var check = await context.Service.CheckAsync(request, TestContext.Current.CancellationToken);
        var result = await context.Service.CreateAsync(request, TestContext.Current.CancellationToken);

        // Assert: the charge is not left counted on the authorization either.
        Assert.False(result.Succeeded);
        Assert.Equal(BankDebitFailure.AuthorizationMismatch, check.Failure);
        Assert.Equal(BankDebitFailure.AuthorizationMismatch, result.Failure);
        Assert.Equal(authorization.ItemId, result.AuthorizationId);
        Assert.Contains(authorization.ItemId, Assert.Single(result.Errors), StringComparison.Ordinal);
        Assert.Empty(context.Store.Entries);
        Assert.Empty(context.Authorizations.Uses);
    }

    [Fact]
    public async Task CreateAsync_WithANarrowerAuthorizationForOtherDigits_IsRefusedUntilStaffCorrectIt()
    {
        // Arrange: the narrower authorization is the one a charge uses.
        var context = new BankDebitsTestContext();
        var account = await context.Ach.AccountAsync("123456789");
        var wrong = context.Authorize("4321", sourceScope: PaymentAuthorizationSourceScope.Record);

        context.Authorize("6789");

        // Act
        var refused = await context.Service.CreateAsync(BankDebitsTestContext.Request(account), TestContext.Current.CancellationToken);

        wrong.Status = PaymentAuthorizationStatus.Revoked;

        var made = await context.Service.CreateAsync(BankDebitsTestContext.Request(account), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(wrong.ItemId, refused.AuthorizationId);
        Assert.True(made.Succeeded, string.Join(' ', made.Errors));
    }

    [Fact]
    public async Task CreateFileAsync_WhenTheAuthorizationNamesOtherDigits_LeavesTheDebitOutAndAsksForAReview()
    {
        // Arrange: two debits wait, and the authorization of the first is changed before the file is made.
        var context = new BankDebitsTestContext();
        var originator = await context.Ach.OriginatorAsync();
        var account = await context.Ach.AccountAsync("123456789");
        var changed = context.Authorize("6789", sourceScope: PaymentAuthorizationSourceScope.Record);

        context.Authorize("6789");
        Assert.True((await context.Service.CreateAsync(BankDebitsTestContext.Request(account, "1"), TestContext.Current.CancellationToken)).Succeeded);
        Assert.True((await context.Service.CreateAsync(BankDebitsTestContext.Request(account, "2", 40m), TestContext.Current.CancellationToken)).Succeeded);
        changed.Last4 = "4321";

        // Act
        var result = await context.Service.CreateFileAsync(new BankDebitFileRequest { OriginatorId = originator.ItemId }, TestContext.Current.CancellationToken);

        // Assert
        var left = context.Store.Entries.Single(debit => debit.Source.Id == "1");
        var sent = context.Store.Entries.Single(debit => debit.Source.Id == "2");

        Assert.Equal(1, result.Ended);
        Assert.Equal(1, result.Count);
        Assert.Equal(40m, result.Total);
        Assert.Contains(changed.ItemId, Assert.Single(result.Problems), StringComparison.Ordinal);
        Assert.Equal(BankDebitStatus.Canceled, left.Status);
        Assert.Equal(BankDebitFailure.AuthorizationMismatch, left.Failure);
        Assert.True(left.NeedsReview);
        Assert.Contains(changed.ItemId, left.ReviewNote, StringComparison.Ordinal);
        Assert.Null(left.Current.FileId);
        Assert.Equal(BankDebitStatus.Batched, sent.Status);
        Assert.Equal(sent.Current.OwnerId, Assert.Single(context.Ach.Entries.Entries).OwnerId);
    }
}
