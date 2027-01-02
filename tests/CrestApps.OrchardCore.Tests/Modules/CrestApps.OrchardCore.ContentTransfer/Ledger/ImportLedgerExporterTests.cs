using System.Text;
using CrestApps.OrchardCore.ContentTransfer.FileFormats;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Modules;
using static CrestApps.OrchardCore.Tests.Modules.ContentTransfer.Ledger.ImportLedgerStoreHarness;

namespace CrestApps.OrchardCore.Tests.Modules.ContentTransfer.Ledger;

/// <summary>
/// The file a person downloads to read a run's rows.
/// </summary>
public sealed class ImportLedgerExporterTests
{
    [Fact]
    public async Task Write_Csv_HoldsEveryRowInWords_WithTheSitesTime()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var harness = await CreateAsync();
        var run = Run("run-1");
        run.Groups["12"] = "Ladder safety";
        await harness.RecordAsync(
            run,
            new ImportLedgerResult { Key = Key("quiz", 1), Outcome = ImportOutcome.Created, Target = new RecordRef("Survey", "s1"), GroupId = "12", Label = "=Final" },
            new ImportLedgerResult { Key = Key("quiz", 2), Outcome = ImportOutcome.NotCarried, Reason = new("TooOld", "2003") },
            new ImportLedgerResult { Key = Key("wiki", 3), Outcome = ImportOutcome.Failed, Reason = new("Unheard") });

        var localClock = new Mock<ILocalClock>();
        localClock.Setup(clock => clock.ConvertToLocalAsync(It.IsAny<DateTimeOffset>())).ReturnsAsync((DateTimeOffset utc) => utc.ToOffset(TimeSpan.FromHours(-7)));
        var text = new Mock<IImportLedgerText>();
        text.SetupGet(words => words.Importer).Returns("Moodle");
        text.Setup(words => words.DescribeKind("quiz")).Returns(new LocalizedString("quiz", "Quizzes"));
        text.Setup(words => words.DescribeReason(It.Is<ImportReason>(reason => reason.Code == "TooOld"))).Returns((ImportReason reason) => new LocalizedString("TooOld", $"It was made in {reason.Values[0]}."));

        await using var session = harness.Store.CreateSession();
        var exporter = new ImportLedgerExporter(harness.Ledger(session), [new CsvContentTransferFileFormatProvider()], [text.Object], localClock.Object, new PassThroughStringLocalizer<ImportLedgerExporter>());
        using var stream = new MemoryStream();

        // Act
        var written = await exporter.WriteAsync(run, new ImportLedgerQuery { RunId = run.ItemId }, ".csv", stream, cancellationToken);

        // Assert
        var lines = Encoding.UTF8.GetString(stream.ToArray()).TrimStart('\uFEFF').Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(3, written);
        Assert.Equal([".csv"], exporter.Extensions);
        Assert.Equal(
            [
                "Kind,Source kind,Source ID,Title,Belongs to,Belongs to ID,Outcome,Reason,Record kind here,Record ID here,Last looked at",
                "Quizzes,quiz,1,'=Final,Ladder safety,12,Created,,Survey,s1,2027-01-01 01:00:00",
                "Quizzes,quiz,2,,,,Not carried,It was made in 2003.,,,2027-01-01 01:00:00",
                "wiki,wiki,3,,,,Failed,Unheard,,,2027-01-01 01:00:00",
            ],
            lines);
    }

    [Fact]
    public async Task Write_AnUnknownFormat_IsRefused()
    {
        // Arrange
        await using var harness = await CreateAsync();
        await using var session = harness.Store.CreateSession();
        var exporter = new ImportLedgerExporter(harness.Ledger(session), [], [], Mock.Of<ILocalClock>(), new PassThroughStringLocalizer<ImportLedgerExporter>());

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() => exporter.WriteAsync(Run("run-1"), new ImportLedgerQuery { RunId = "run-1" }, ".pdf", Stream.Null, TestContext.Current.CancellationToken));
    }
}
