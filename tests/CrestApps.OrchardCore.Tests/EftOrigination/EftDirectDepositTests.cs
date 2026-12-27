using System.Text;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.EftOrigination;

/// <summary>
/// Canadian deposits from the disbursement to the bank's file, its numbers and what the bank sends back.
/// </summary>
public sealed class EftDirectDepositTests
{
    [Fact]
    public async Task Release_PayAndAnotherPayment_WritesOneFileWithTheirCodesAndReferences()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var origin = await context.OriginAsync(profile => profile.TransactionCode = "460");
        var pay = await context.DisburseAsync(origin, await context.PayeeAsync(), DisbursementsConstants.PayStatementSourceKind, "statement-1");
        var bill = await context.DisburseAsync(origin, await context.PayeeAsync("lee"), "Bill", "bill-1", 99.95m);

        // Act
        var (batch, errors) = await context.ReleaseAsync(pay, bill);

        // Assert
        Assert.Empty(errors);
        Assert.Equal("eft-20261113-0001.txt", batch.FileName);
        Assert.Equal((DisbursementStatus.Submitted, DisbursementStatus.Submitted), (pay.Status, bill.Status));
        Assert.Equal(("0001-000001", "0001-000002"), (pay.TraceNumber, bill.TraceNumber));
        var records = await RecordsAsync(context, batch);
        Assert.Equal("ACZ", string.Concat(records.Select(record => record[0])));
        Assert.Equal("200" + "0000125050" + "026320" + "000112345" + "1234567     ", records[1].Substring(24, 40));
        Assert.Equal("460" + "0000009995", records[1].Substring(264, 13));
        Assert.Contains("0001-000002", records[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Release_FilesInOrder_CountOnFromTheFirstNumberAndStartOverAfter9999()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var origin = await context.OriginAsync(profile => profile.FirstFileCreationNumber = 9999);
        var payee = await context.PayeeAsync();

        // Act
        var (last, _) = await context.ReleaseAsync(await context.DisburseAsync(origin, payee, "Bill", "1"));
        var (first, _) = await context.ReleaseAsync(await context.DisburseAsync(origin, payee, "Bill", "2"));

        // Assert
        Assert.Equal("9999", (await RecordsAsync(context, last))[0].Substring(20, 4));
        Assert.Equal("0001", (await RecordsAsync(context, first))[0].Substring(20, 4));
    }

    [Fact]
    public async Task Release_MoreThanTheLimit_IsRefusedAndTakesNoFileNumber()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var origin = await context.OriginAsync(profile => profile.MaxFileCredits = 100m);
        var payee = await context.PayeeAsync();

        // Act
        var (_, errors) = await context.ReleaseAsync(await context.DisburseAsync(origin, payee, "Bill", "1", 100.01m));
        var (sent, _) = await context.ReleaseAsync(await context.DisburseAsync(origin, payee, "Bill", "2", 100m));

        // Assert
        Assert.Single(errors);
        Assert.Equal("eft-20261113-0001.txt", sent.FileName);
    }

    [Fact]
    public async Task Release_WithoutAnOriginator_SaysWhatToSetUp()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var origin = await context.Banking.CreateCanadianAsync("7654321", name: "Operating");
        var payment = await context.DisburseAsync(origin, await context.PayeeAsync(), "Bill", "1");

        // Act
        var (batch, errors) = await context.ReleaseAsync(payment);

        // Assert
        Assert.Contains("EFT originator", Assert.Single(errors), StringComparison.Ordinal);
        Assert.False(batch.HasFile);
    }

    [Fact]
    public async Task CreateBatch_OfUnitedStatesDollars_IsRefused()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var payment = await context.Disbursements.AchAsync(await context.Disbursements.OriginAsync(), await context.Disbursements.PayeeAsync());

        // Act
        var (batch, problems) = await context.Disbursements.Service.CreateBatchAsync(DisbursementsConstants.Providers.Cpa005, [payment.ItemId], new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(batch);
        Assert.Contains(problems, problem => problem.Contains("Canadian dollars", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ABankAccountOfAnOriginator_IsInUse()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var origin = await context.OriginAsync();
        var free = await context.Banking.CreateCanadianAsync("5555555", new PartyRef("Staff", "kim"));
        var usage = new EftOriginationBankAccountUsage(context.Profiles, RecipeRoundTrip.Localizer<EftOriginationBankAccountUsage>());

        // Act + Assert
        Assert.NotNull(await usage.GetUsageAsync(origin, TestContext.Current.CancellationToken));
        Assert.Null(await usage.GetUsageAsync(free, TestContext.Current.CancellationToken));
    }

    private static async Task<string[]> RecordsAsync(EftOriginationTestContext context, DisbursementBatch batch)
        => Encoding.ASCII.GetString(await context.Disbursements.Files.ReadAsync(batch.ItemId, TestContext.Current.CancellationToken))
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
}
