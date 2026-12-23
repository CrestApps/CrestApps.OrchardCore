using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.SourceAccess;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// A bank file of two entries, sent unless a test asks otherwise, that the bank sends something back about.
/// </summary>
internal sealed record AchReturnTest(
    AchOriginationTestContext Context,
    RecordingAchEntryHandler Handler,
    BankAccount FirstAccount,
    BankAccount SecondAccount,
    AchOriginatedEntry First,
    AchOriginatedEntry Second)
{
    /// <summary>
    /// The source the file's entries belong to.
    /// </summary>
    public const string Source = "Payroll";

    public AchOriginatedFile File => Context.Files.Entries[0];

    public static async Task<AchReturnTest> CreateAsync(bool debit = false, StubAchFileTransport transport = null, bool sent = true)
    {
        var context = new AchOriginationTestContext();
        var handler = new RecordingAchEntryHandler();

        context.Handlers.Add(handler);

        if (transport is not null)
        {
            context.Transports.Add(transport);
        }

        var profile = await context.OriginatorAsync(change: profile => profile.TransportName = transport?.Name);
        var first = await context.AccountAsync("123456789", "pat");
        var second = await context.AccountAsync("5550001112222", "lee");
        var request = AchOriginationTestContext.Request(profile, "group-1", AchOriginationTestContext.Entry(first, "p1", 10m, debit), AchOriginationTestContext.Entry(second, "p2", 20m, debit));

        request.SourceKind = Source;

        var result = await context.FileService.CreateAsync(request, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        if (sent)
        {
            var marked = await context.FileService.MarkTransmittedAsync(result.File.ItemId, "pat", TestContext.Current.CancellationToken);

            Assert.True(marked.Succeeded, marked.Message);
        }

        return new AchReturnTest(context, handler, first, second, context.Entries.Entries[0], context.Entries.Entries[1]);
    }

    public Task<AchReturnImportResult> ImportAsync(string content, bool applyNotices = false, SourceAccessFilter access = null)
        => Context.ReturnService.ImportAsync(new AchReturnImportRequest { Content = content, FileName = "returns.txt", ApplyNotices = applyNotices, Access = access }, TestContext.Current.CancellationToken);

    public async Task<string> NumberOfAsync(BankAccount account)
        => await Context.Banking.Service.RevealAccountNumberAsync(account, "test", TestContext.Current.CancellationToken);
}
