using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Disbursements;

namespace CrestApps.OrchardCore.Tests.Ach;

/// <summary>
/// The bank files Direct Deposit writes, compared byte for byte with files captured from the writer before the Nacha
/// code moved out of Banking.Core into the ACH library: the same batch must give the same file.
/// </summary>
public sealed class DirectDepositGoldenFileTests
{
    private static readonly DateOnly _arrival = new(2026, 11, 16);

    // Captured from NachaFileWriter in Banking.Core before the move, with the SHA-256 of each file.
    private static readonly Dictionary<string, (string Sha256, string[] Lines)> _golden = new(StringComparer.Ordinal)
    {
        ["Credits"] = (
            "6F7AAB573A8E70558B4F6B72D9FD74BD69318D04CCDEE3A637F645EE2B2D9391",
            [
                "101 02100002111234567892611131500A094101FIRST BANK             CONTOSO LTD                    ",
                "5220CONTOSO LTD                         1123456789PPDPAYROLL         261116   1021000020000001",
                "622021000021123456789        0000125050PAT            PAT DOE-ZOE             0021000020000001",
                "6320210000215550001112222    0000098007LEE            PAT DOE-ZOE             0021000020000002",
                "822000000200042000040000000000000000002230571123456789                         021000020000001",
                "9000001000001000000020004200004000000000000000000223057                                       ",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
            ]),
        ["Prenotes"] = (
            "60E1CC385FE4390040B50596E71F87A98156F51003222F00F185DA18E4A26430",
            [
                "101 02100002111234567892611131500A094101FIRST BANK             CONTOSO LTD                    ",
                "5220CONTOSO LTD                         1123456789PPDPAYROLL         261116   1021000020000001",
                "623021000021123456789        0000000000PAT            PAT DOE-ZOE             0021000020000001",
                "6330210000215550001112222    0000000000LEE            PAT DOE-ZOE             0021000020000002",
                "822000000200042000040000000000000000000000001123456789                         021000020000001",
                "9000001000001000000020004200004000000000000000000000000                                       ",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
            ]),
        ["Offset"] = (
            "5E6EA910E8422E0034FF0CA34B0CB40D4B29F20C88F2ABEA813EE07B80C9540C",
            [
                "101 02100002111234567892611131500A094101FIRST BANK             CONTOSO LTD                    ",
                "5200CONTOSO LTD                         1123456789PPDPAYROLL         261116   1021000020000001",
                "622021000021123456789        0000125050PAT            PAT DOE-ZOE             0021000020000001",
                "6320210000215550001112222    0000000001LEE            PAT DOE-ZOE             0021000020000002",
                "627021000021900000001        0000125051               CONTOSO LTD             0021000020000003",
                "820000000300063000060000001250510000001250511123456789                         021000020000001",
                "9000001000001000000030006300006000000125051000000125051                                       ",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
            ]),
        ["Business"] = (
            "D6DBE1D2C8C4A6B6EC88E67583E7996EB46CB88713A0FEB4F3873BE5F9A75A48",
            [
                "101 02100002111234567892611131500A094101FIRST BANK             CONTOSO LTD                    ",
                "5220CONTOSO LTD                         1123456789CCDPAYROLL         261116   1021000020000001",
                "622021000021123456789        0001500000FABRIKAM       FABRIKAM, INC.          0021000020000001",
                "6320210000215550001112222    0000004242FABRIKAM       FABRIKAM, INC.          0021000020000002",
                "822000000200042000040000000000000000015042421123456789                         021000020000001",
                "9000001000001000000020004200004000000000000000001504242                                       ",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
            ]),
        ["Mixed"] = (
            "6E7D8294D895038F818F303D27DC26869B0AAA2A5DDB92FB41C04FB4559C89C4",
            [
                "101 02100002111234567892611131500A094101FIRST BANK             CONTOSO LTD                    ",
                "5200CONTOSO LTD                         1123456789PPDPAYROLL         261116   1021000020000001",
                "622021000021123456789        0000125050PAT            PAT DOE-ZOE             0021000020000001",
                "6330210000215550001112222    0000000000LEE            PAT DOE-ZOE             0021000020000002",
                "627021000021900000001        0000125050               CONTOSO LTD             0021000020000003",
                "820000000300063000060000001250500000001250501123456789                         021000020000001",
                "5200CONTOSO LTD                         1123456789CCDPAYROLL         261116   1021000020000002",
                "6320210000215550001112222    0000030000FABRIKAM       FABRIKAM, INC.          0021000020000004",
                "627021000021900000001        0000030000               CONTOSO LTD             0021000020000005",
                "820000000200042000040000000300000000000300001123456789                         021000020000002",
                "9000002000002000000050010500010000000155050000000155050                                       ",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
                "9999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999",
            ]),
    };

    public static TheoryData<string> Scenarios
        => new(_golden.Keys);

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task DirectDepositFile_IsByteIdenticalToTheFileWrittenBeforeTheMove(string scenario)
    {
        // Arrange
        var (sha256, lines) = _golden[scenario];
        var expected = string.Join("\r\n", lines) + "\r\n";

        // Act
        var text = await FileOfAsync(scenario);

        // Assert
        Assert.Equal(sha256, Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(expected))));
        Assert.Equal(expected, text);
    }

    [Fact]
    public async Task DirectDepositFile_WithAnOffsetInEachBatch_TakesEveryTraceNumberFromTheSeries()
    {
        // Arrange: earlier files used the series up to 100. The file has a PPD batch of two entries and a CCD batch of
        // one, each with its offset: five trace numbers, the fifth once numbered by its position in the file instead.
        var expected = Enumerable.Range(101, 5).Select(sequence => AchTraceNumbers.Create("02100002", sequence)).ToList();

        // Act
        var text = await FileOfAsync("Mixed", firstTraceSequence: 101);
        var traces = text.Split("\r\n").Where(line => line.StartsWith('6')).Select(line => line.Substring(79, 15)).ToList();

        // Assert
        Assert.Equal(expected, traces);
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    [InlineData("PrenotesWithOffset")]
    public async Task DirectDepositFile_TakesExactlyTheTraceNumbersItUses(string scenario)
    {
        // Arrange
        var context = new DisbursementsTestContext();

        // Act
        var text = await FileOfAsync(scenario, firstTraceSequence: 101, context);
        var traces = text.Split("\r\n").Where(line => line.StartsWith('6')).Select(line => line.Substring(79, 15)).ToList();
        var last = await context.Numbers.GetLastAsync("Disbursements:Trace:02100002", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(Enumerable.Range(101, traces.Count).Select(sequence => AchTraceNumbers.Create("02100002", sequence)), traces);
        Assert.Equal(100 + traces.Count, last);
    }

    internal static async Task<string> FileOfAsync(string scenario, long firstTraceSequence = 0, DisbursementsTestContext context = null)
    {
        context ??= new DisbursementsTestContext();

        if (firstTraceSequence > 0)
        {
            await context.Numbers.SetNextAsync("Disbursements:Trace:02100002", firstTraceSequence, TestContext.Current.CancellationToken);
        }

        var origin = await context.OriginAsync(offset: scenario is "Offset" or "Mixed" or "PrenotesWithOffset");
        var pat = await context.PayeeAsync("123456789", staffId: "pat");
        var lee = await context.PayeeAsync("5550001112222", staffId: "lee");

        lee.Kind = BankAccountKind.Savings;
        await context.Banking.Manager.UpdateAsync(lee, cancellationToken: TestContext.Current.CancellationToken);

        var ids = new List<string>();

        async Task AddAsync(BankAccount payee, decimal amount, string sourceId, bool business = false, bool prenote = false)
        {
            var result = await context.Service.CreateAsync(new DisbursementRequest
            {
                Payee = business ? new PartyRef("Vendor", "fabrikam") : payee.Owner,
                PayeeName = business ? "Fabrikam, Inc." : "Pat Doe-Zoë",
                Amount = amount,
                Method = "Ach",
                SourceBankAccountId = origin.ItemId,
                DestinationBankAccountId = payee.ItemId,
                SourceKind = prenote ? "BankAccountPrenote" : "PayStatement",
                SourceId = sourceId,
                IsBusinessPayee = business,
                IsPrenote = prenote,
            }, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
            ids.Add(result.Disbursement.ItemId);
        }

        switch (scenario)
        {
            case "Credits":
                await AddAsync(pat, 1250.50m, "statement-1");
                await AddAsync(lee, 980.07m, "statement-2");
                break;

            case "Prenotes" or "PrenotesWithOffset":
                await AddAsync(pat, 0m, "prenote-1", prenote: true);
                await AddAsync(lee, 0m, "prenote-2", prenote: true);
                break;

            case "Offset":
                await AddAsync(pat, 1250.50m, "statement-1");
                await AddAsync(lee, 0.01m, "statement-2");
                break;

            case "Business":
                await AddAsync(pat, 15000m, "bill-1", business: true);
                await AddAsync(lee, 42.42m, "bill-2", business: true);
                break;

            case "Mixed":
                await AddAsync(pat, 1250.50m, "statement-1");
                await AddAsync(lee, 300m, "bill-1", business: true);
                await AddAsync(lee, 0m, "prenote-1", prenote: true);
                break;
        }

        var (batch, problems) = await context.Service.CreateBatchAsync("Nacha", ids, _arrival, TestContext.Current.CancellationToken);

        Assert.Empty(problems);
        Assert.Empty(await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken));

        return Encoding.ASCII.GetString(context.Files.Files[batch.ItemId]);
    }
}
