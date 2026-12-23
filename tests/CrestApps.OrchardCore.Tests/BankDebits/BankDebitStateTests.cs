using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// What each thing that can happen does to a debit in each of its states.
/// </summary>
public sealed class BankDebitStateTests
{
    private readonly BankDebitsTestContext _context = new();

    [Theory]
    [InlineData("Paid", "Waiting", BankDebitStatus.Canceled, true)]
    [InlineData("Paid", "Again", BankDebitStatus.Returned, true)]
    [InlineData("Paid", "InFile", BankDebitStatus.Canceled, true)]
    [InlineData("Paid", "Sent", BankDebitStatus.Transmitted, true)]
    [InlineData("Paid", "Settling", BankDebitStatus.Settling, true)]
    [InlineData("Paid", "Cleared", BankDebitStatus.Cleared, false)]
    [InlineData("Revoked", "Waiting", BankDebitStatus.Canceled, false)]
    [InlineData("Revoked", "Again", BankDebitStatus.Returned, false)]
    [InlineData("Revoked", "InFile", BankDebitStatus.Canceled, false)]
    [InlineData("Revoked", "Sent", BankDebitStatus.Transmitted, true)]
    [InlineData("Revoked", "Settling", BankDebitStatus.Settling, true)]
    [InlineData("Revoked", "Cleared", BankDebitStatus.Cleared, false)]
    [InlineData("Closed", "Waiting", BankDebitStatus.Canceled, false)]
    [InlineData("Closed", "Again", BankDebitStatus.Returned, false)]
    [InlineData("Closed", "InFile", BankDebitStatus.Canceled, false)]
    [InlineData("Closed", "Sent", BankDebitStatus.Transmitted, true)]
    [InlineData("Closed", "Settling", BankDebitStatus.Settling, true)]
    [InlineData("Closed", "Cleared", BankDebitStatus.Cleared, false)]
    [InlineData("Changed", "Waiting", BankDebitStatus.Canceled, false)]
    [InlineData("Changed", "Again", BankDebitStatus.Returned, false)]
    [InlineData("Changed", "InFile", BankDebitStatus.Canceled, false)]
    [InlineData("Changed", "Sent", BankDebitStatus.Transmitted, true)]
    [InlineData("Changed", "Settling", BankDebitStatus.Settling, true)]
    [InlineData("Changed", "Cleared", BankDebitStatus.Cleared, false)]
    public async Task WhenTheDebitMayNoLongerBeMade_ItEnds_OrAPersonDealsWithWhatTheBankHas(string what, string state, BankDebitStatus expected, bool needsReview)
    {
        // Arrange
        var (account, authorization, debit, fileId) = await ReachAsync(state);

        // Act
        switch (what)
        {
            case "Paid":
                _context.Balances.Owed["1"] = 0m;
                break;
            case "Revoked":
                authorization.Status = PaymentAuthorizationStatus.Revoked;
                break;
            case "Closed":
                Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, BankAccountStatus.Closed, "Closed by its owner", cancellationToken: TestContext.Current.CancellationToken));
                break;
            default:
                _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddMinutes(1);
                Assert.Empty(_context.Ach.Banking.Service.ApplyNumbers(account, null, "555000111"));
                break;
        }

        await _context.Service.StopAsync(account.ItemId, authorization.ItemId, TestContext.Current.CancellationToken);
        await _context.Service.AdvanceAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((expected, needsReview), (debit.Status, debit.NeedsReview));
        Assert.Equal(state == "Again" ? "R01" : null, debit.ReturnCode);

        if (fileId is not null)
        {
            // Only a file that never left the site is given up.
            Assert.Equal(state == "InFile" ? AchFileStatus.Rejected : AchFileStatus.Transmitted, _context.Ach.Files.Entries.Single(file => file.ItemId == fileId).Status);
        }

        var files = _context.Ach.Files.Entries.Count;

        await _context.Service.CreateFileAsync(new BankDebitFileRequest { OriginatorId = _context.Ach.Profiles.Entries.Single().ItemId }, TestContext.Current.CancellationToken);
        Assert.Equal(files, _context.Ach.Files.Entries.Count);
    }

    [Theory]
    [InlineData("InFile", BankDebitStatus.Created, false)]
    [InlineData("Sent", BankDebitStatus.Created, false)]
    [InlineData("Settling", BankDebitStatus.Created, false)]
    [InlineData("Cleared", BankDebitStatus.Returned, true)]
    public async Task WhenTheBankRefusesTheFile_TheDebitWaitsAgain_OrIsUndoneOnceItCleared(string state, BankDebitStatus expected, bool needsReview)
    {
        // Arrange
        var (_, _, debit, fileId) = await ReachAsync(state);

        // Act
        var result = await _context.Ach.FileService.RejectAsync(fileId, "Wrong company id", notProcessed: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Message);
        Assert.Equal((expected, needsReview), (debit.Status, debit.NeedsReview));
    }

    // One by a schedule and one by hand, each with a key of its own.
    [Fact]
    public async Task TwoDebitsOfOneBalance_AskedForAtTheSameTime_NeverBothGoOut()
    {
        // Arrange
        var originator = await _context.Ach.OriginatorAsync();
        var account = await _context.Ach.AccountAsync("123456789");

        _context.Authorize("6789");

        var requests = Enumerable.Range(1, 5).Select(number =>
        {
            var request = BankDebitsTestContext.Request(account);

            request.IdempotencyKey = "try-" + number;

            return request;
        }).ToArray();

        // Act
        var results = await Task.WhenAll(requests.Select(request => Task.Run(() => _context.Service.CreateAsync(request, TestContext.Current.CancellationToken))));

        await _context.FileAsync(originator);

        // Assert
        Assert.Single(results, result => result.Succeeded);
        Assert.Single(_context.Store.Entries);
        Assert.Single(_context.Ach.Entries.Entries);
    }

    private async Task<(BankAccount Account, PaymentAuthorization Authorization, BankDebit Debit, string FileId)> ReachAsync(string state)
    {
        var originator = await _context.Ach.OriginatorAsync();
        var account = await _context.Ach.AccountAsync("123456789");
        var authorization = _context.Authorize("6789");
        var created = await _context.Service.CreateAsync(BankDebitsTestContext.Request(account), TestContext.Current.CancellationToken);

        Assert.True(created.Succeeded, string.Join(' ', created.Errors));

        var debit = created.Debit;

        if (state == "Waiting")
        {
            return (account, authorization, debit, null);
        }

        var fileId = await _context.FileAsync(originator);

        if (state != "InFile")
        {
            await _context.SendAsync(fileId);
        }

        if (state == "Again")
        {
            await _context.ReturnAsync(debit, "R01");
            Assert.Equal((BankDebitStatus.Created, 2), (debit.Status, debit.Presentments.Count));

            // Late enough for it to go in a file again.
            _context.Ach.Banking.Now = new DateTime(2026, 11, 18, 15, 0, 0, DateTimeKind.Utc);
        }

        if (state is "Settling" or "Cleared")
        {
            await AdvanceOnAsync(16);
        }

        if (state == "Cleared")
        {
            await AdvanceOnAsync(23);
        }

        return (account, authorization, debit, fileId);
    }

    private async Task AdvanceOnAsync(int day)
    {
        _context.Ach.Banking.Now = new DateTime(2026, 11, day, 15, 0, 0, DateTimeKind.Utc);
        await _context.Service.AdvanceAsync(TestContext.Current.CancellationToken);
    }
}
