using System.Text;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// The file the business sends to its bank, read back column by column against the Nacha record layout. No bank has accepted
/// such a file yet.
/// </summary>
public sealed class BankDebitFileFormatTests
{
    [Theory]
    [InlineData(BankAccountHolderType.Business, "CCD")]
    [InlineData(BankAccountHolderType.Consumer, "WEB")]
    public async Task CreateFileAsync_WritesADebitBatch_WithTheEntryClassOfTheAccountHolder(BankAccountHolderType holder, string secCode)
    {
        // Arrange
        var context = new BankDebitsTestContext();
        var originator = await context.Ach.OriginatorAsync();
        var account = await context.Ach.AccountAsync("123456789");

        context.Authorize("6789").Put(new BankDebitAuthorizationDetails { HolderType = holder });
        Assert.True((await context.Service.CreateAsync(BankDebitsTestContext.Request(account, "1", 125.50m), TestContext.Current.CancellationToken)).Succeeded);
        Assert.True((await context.Service.CreateAsync(BankDebitsTestContext.Request(account, "2", 40m), TestContext.Current.CancellationToken)).Succeeded);

        // Act
        var fileId = await context.FileAsync(originator);

        // Assert
        var lines = Encoding.ASCII.GetString(context.Ach.Contents.Contents[fileId]).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var header = Assert.Single(lines, line => line[0] == '5');
        var entries = lines.Where(line => line[0] == '6').ToList();
        var control = Assert.Single(lines, line => line[0] == '8');
        var end = lines.First(line => line[0] == '9');

        Assert.All(lines, line => Assert.Equal(94, line.Length));
        Assert.Equal(0, lines.Length % 10);

        // Debits only, for the Monday after.
        Assert.Equal("225", header[1..4]);
        Assert.Equal(secCode, header[50..53]);
        Assert.Equal("PAYMENT   ", header[53..63]);
        Assert.Equal("261116", header[69..75]);

        // A debit of a checking account at the payer's bank.
        Assert.Equal(2, entries.Count);
        Assert.All(entries, entry => Assert.Equal("27", entry[1..3]));
        Assert.All(entries, entry => Assert.Equal("021000021", entry[3..12]));
        Assert.All(entries, entry => Assert.Equal("123456789".PadRight(17), entry[12..29]));
        Assert.Equal(["0000012550", "0000004000"], entries.Select(entry => entry[29..39]));
        Assert.Equal(context.Store.Entries.Select(debit => debit.Current.TraceNumber), entries.Select(entry => entry[79..94]));

        // Two entries, the sum of their banks' numbers, and all of the money on the debit side.
        Assert.Equal("225000002" + "0004200004" + "000000016550" + "000000000000", control[1..44]);
        Assert.Equal("000000016550" + "000000000000", end[31..55]);
    }

    [Fact]
    public async Task ADebitThatIsPresentedAgain_IsInABatchOfItsOwnThatSaysSo()
    {
        // Arrange
        var context = new BankDebitsTestContext();
        var originator = await context.Ach.OriginatorAsync();
        var account = await context.Ach.AccountAsync("123456789");

        context.Authorize("6789");

        var debit = (await context.Service.CreateAsync(BankDebitsTestContext.Request(account), TestContext.Current.CancellationToken)).Debit;

        await context.SendAsync(await context.FileAsync(originator));
        context.Ach.Banking.Now = context.Ach.Banking.Now.AddDays(4);
        await context.ReturnAsync(debit, "R01");
        Assert.Equal(BankDebitStatus.Created, debit.Status);
        context.Ach.Banking.Now = debit.NotBefore.Value.ToDateTime(new TimeOnly(15, 0), DateTimeKind.Utc);
        Assert.True((await context.Service.CreateAsync(BankDebitsTestContext.Request(account, "2"), TestContext.Current.CancellationToken)).Succeeded);

        // Act
        var fileId = await context.FileAsync(originator);

        // Assert
        var headers = Encoding.ASCII.GetString(context.Ach.Contents.Contents[fileId])
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Where(line => line[0] == '5')
            .Select(line => line[53..63]);

        Assert.Equal(["PAYMENT   ", "RETRY PYMT"], headers);
    }
}
