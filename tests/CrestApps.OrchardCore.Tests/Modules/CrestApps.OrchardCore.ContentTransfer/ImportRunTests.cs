using System.Data;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.BackgroundTasks;
using CrestApps.OrchardCore.ContentTransfer.Models;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.ContentTransfer;

/// <summary>
/// #1800: a row whose save failed rolled its batch back and ended the run, so the rows before it were saved again for each bad
/// row of the batch, with every effect outside the database again (a mail, a call to another system), and each bad row
/// opened and read the whole file again. A row that stopped the runs of the first batch was never skipped, because every
/// run that starts at the first row forgot it.
/// </summary>
public sealed class ImportRunTests
{
    [Fact]
    public async Task ABatchWithSeveralBadRows_SavesEachGoodRowAtMostTwice_AndImportsItOnce()
    {
        // Arrange: two batches of ten, with two bad rows in the first and one in the second.
        await using var harness = await ImportRunHarness.CreateAsync(Titles(20), batchSize: 10);
        harness.FailAlways("Row 04", "Row 07", "Row 15");

        // Act
        await harness.RunAsync();

        // Assert
        var good = Titles(20).Except(["Row 04", "Row 07", "Row 15"]).ToArray();
        var progress = await harness.ProgressAsync();
        Assert.Equal(good, await harness.SavedAsync());
        Assert.All(good, title => Assert.InRange(harness.Attempts(title), 1, 2));
        Assert.Equal([4, 7, 15], progress.Errors.Order());
        Assert.Equal(17, progress.ImportedCount);
        Assert.Equal(20, progress.CurrentRow);
        Assert.Equal(20, progress.TotalProcessed);
        Assert.Equal(ContentTransferEntryStatus.CompletedWithErrors, (await harness.EntryAsync()).Status);
    }

    [Fact]
    public async Task ABadRow_IsTriedOnce_AndKeepsItsError()
    {
        // Arrange
        await using var harness = await ImportRunHarness.CreateAsync(Titles(6), batchSize: 3);
        harness.FailAlways("Row 02");

        // Act
        await harness.RunAsync();

        // Assert
        var progress = await harness.ProgressAsync();
        Assert.Equal(1, harness.Attempts("Row 02"));
        Assert.Contains("'Row 02' can't be saved.", Assert.Single(progress.ErrorMessages).Value, StringComparison.Ordinal);
        Assert.Empty(progress.FailedWriteRows ?? []);
    }

    [Fact]
    public async Task ManyBadRows_OpenTheFileOnce()
    {
        // Arrange: one bad row in every batch.
        await using var harness = await ImportRunHarness.CreateAsync(Titles(50), batchSize: 5);
        harness.FailAlways([.. Titles(50).Where((_, index) => index % 5 == 2)]);

        // Act
        await harness.RunAsync();

        // Assert
        Assert.Equal(40, (await harness.SavedAsync()).Length);
        Assert.Equal(1, harness.FileOpened);
    }

    [Fact]
    public async Task ARowOfTheFirstBatchThatStoppedTwoRuns_IsSkipped()
    {
        // Arrange: what two runs that stopped on the first row leave: no saved row, and the row they stopped on.
        await using var harness = await ImportRunHarness.CreateAsync(Titles(3), batchSize: 10, progress: part =>
        {
            part.StalledRow = 1;
            part.StalledRowAttempts = 2;
        });

        // Act
        await harness.RunAsync();

        // Assert
        var progress = await harness.ProgressAsync();
        Assert.Equal(["Row 02", "Row 03"], await harness.SavedAsync());
        Assert.Equal(0, harness.Attempts("Row 01"));
        Assert.Equal([1], progress.Errors);
        Assert.Equal("Stopped responding", Assert.Single(progress.ErrorCategories).Key);
    }

    /// <summary>
    /// An importer that saves its rows together, or a filter that looks them up together, is watched as the first row of the
    /// batch, which may be a good one.
    /// </summary>
    [Fact]
    public async Task AFirstBatchThatStoppedTheRuns_FailsTheImport_AndBlamesNoRow()
    {
        // Arrange
        await using var harness = await ImportRunHarness.CreateAsync(Titles(5), batchSize: 3);
        var batch = new ImportRowRange(1, 3);

        // Act
        await harness.StopRunOnRowAsync(row: 1, batch, isWholeBatch: true);
        await harness.StopRunOnRowAsync(row: 1, batch, isWholeBatch: true);
        var twice = await harness.EntryAsync();
        await harness.StopRunOnRowAsync(row: 1, batch, isWholeBatch: true);
        var failed = await harness.EntryAsync();

        // Assert
        Assert.Equal(ContentTransferEntryStatus.New, twice.Status);
        Assert.Equal(ContentTransferEntryStatus.Failed, failed.Status);
        Assert.Equal("Importing the rows 1 to 3 stopped responding 3 times.", failed.Error);
        Assert.Equal(0, failed.GetOrCreate<ImportFileProcessStatsPart>().StalledRow);
    }

    [Fact]
    public async Task AFirstBatchThatStoppedTwoRuns_LosesNoRow_WhenItWorksAgain()
    {
        // Arrange
        await using var harness = await ImportRunHarness.CreateAsync(Titles(5), batchSize: 3);
        await harness.StopRunOnRowAsync(row: 1, new ImportRowRange(1, 3), isWholeBatch: true);
        await harness.StopRunOnRowAsync(row: 1, new ImportRowRange(1, 3), isWholeBatch: true);

        // Act
        await harness.RunAsync();

        // Assert
        Assert.Equal(Titles(5), await harness.SavedAsync());
        Assert.Empty((await harness.ProgressAsync()).Errors);
    }

    // A row may stop the run anywhere in its batch, so the good rows before it already ran once.
    [Fact]
    public async Task ABatchWithARowThatStoppedTheRun_GoesOnRowByRow_AndTheLaterOnesInBatches()
    {
        // Arrange
        await using var harness = await ImportRunHarness.CreateAsync(Titles(20), batchSize: 5);
        harness.FailAlways("Row 03", "Row 16");

        // Act
        await harness.StopRunOnRowAsync(row: 2, new ImportRowRange(1, 5));
        var stopped = await harness.ProgressAsync();
        await harness.RunAsync();

        // Assert: the bad row of the batch that was stopped repeats no other row, the one of a later batch does.
        Assert.Equal((1, 5), (stopped.RowByRowFrom, stopped.RowByRowUntil));
        Assert.Equal(1, harness.Attempts("Row 01"));
        Assert.Equal(1, harness.Attempts("Row 02"));
        Assert.Equal(2, harness.Attempts("Row 15"));
        Assert.Equal(Titles(20).Except(["Row 03", "Row 16"]), await harness.SavedAsync());
    }

    // Rows a filter skips never fill a batch, so more rows, or longer ones, than are kept can follow the last saved one.
    [Theory]
    [InlineData(ImportRunFile.MaxKeptRows + 5, 0, 1_000)]
    [InlineData(105, ImportRunFile.MaxKeptCharacters / 100, 10)]
    public async Task ABadRowFarPastTheLastSavedOne_ReadsTheOpenFileAgain_AndFiltersInBatches(int rows, int length, int batchSize)
    {
        // Arrange: every row but the last two is skipped, and the first of these can't be saved.
        string[] titles = [.. Titles(rows).Select(title => title + new string('x', length))];
        var filter = new SkipAllBut(titles[^2..]);
        await using var harness = await ImportRunHarness.CreateAsync(titles, batchSize, services => services
            .AddSingleton<IContentImportRowFilter>(filter));
        harness.FailAlways(titles[^2]);

        // Act
        await harness.RunAsync();

        // Assert
        var progress = await harness.ProgressAsync();
        Assert.Equal([titles[^1]], await harness.SavedAsync());
        Assert.Equal(titles.Length, progress.CurrentRow);
        Assert.Equal(titles.Length, progress.TotalProcessed);
        Assert.Equal(titles.Length - 1, progress.Errors.Count);
        Assert.Equal(1, harness.FileOpened);

        // Each of the ten full batches twice, and the last five rows once together and then one by one.
        Assert.InRange(filter.Batches, 20, 26);
    }

    [Fact]
    public async Task ACsvFileWithMoreRowsThanTheSiteAllows_FailsBeforeItsFirstRow()
    {
        // Arrange
        await using var harness = await ImportRunHarness.CreateAsync(Titles(5), batchSize: 2, services => services
            .Configure<ContentImportOptions>(options => options.MaxCsvRows = 4));

        // Act
        await harness.RunUntilAFailedRunAsync();

        // Assert
        Assert.Empty(await harness.SavedAsync());
        Assert.Equal(0, harness.Attempts("Row 01"));
        Assert.Contains("more than 4 rows", (await harness.EntryAsync()).Error, StringComparison.Ordinal);
    }

    // Such a target may make one record of several rows, as the import of agreements does, and a record made of the first row
    // alone would refuse the others.
    [Fact]
    public async Task ATargetThatImportsItsRowsItself_KeepsItsBatches_AfterAFailure()
    {
        // Arrange: the first batch failed in an earlier run.
        var batches = new List<int>();
        var target = new Mock<IContentTransferRecordImporter>();
        target.Setup(importer => importer.ImportAsync(It.IsAny<ContentTransferImportBatch>(), It.IsAny<CancellationToken>()))
            .Callback((ContentTransferImportBatch batch, CancellationToken _) => batches.Add(batch.Rows.Count))
            .Returns(Task.CompletedTask);
        await using var harness = await ImportRunHarness.CreateAsync(
            Titles(10),
            batchSize: 5,
            services => services.AddSingleton(Mock.Of<IContentTransferImportTargetResolver>(resolver => resolver.FindAsync(It.IsAny<string>()) == Task.FromResult<IContentTransferImportTarget>(target.Object))),
            part => (part.RowByRowFrom, part.RowByRowUntil) = (1, 5));

        // Act
        await harness.RunAsync();

        // Assert
        Assert.Equal([5, 5], batches);
    }

    [Theory]
    [InlineData(0, 0, 0, 11, 20, 11, 20)]
    [InlineData(11, 20, 20, 11, 14, 11, 20)]
    [InlineData(11, 20, 20, 18, 27, 11, 27)]
    [InlineData(11, 20, 27, 21, 30, 21, 30)]
    [InlineData(11, 20, 20, 31, 40, 31, 40)]
    [InlineData(11, 20, 20, 0, 0, 11, 20)]
    public void OnlyTheRowsOfAFailedBatch_GoOnRowByRow(int from, int batchEnd, int until, int first, int last, int expectedFrom, int expectedUntil)
    {
        // Arrange
        var progress = new ImportFileProcessStatsPart { RowByRowFrom = from, RowByRowBatchEnd = batchEnd, RowByRowUntil = until };

        // Act
        ImportFilesBackgroundTask.GoOnRowByRow(progress, new ImportRowRange(first, last));

        // Assert
        Assert.Equal((expectedFrom, expectedUntil), (progress.RowByRowFrom, progress.RowByRowUntil));
    }

    [Fact]
    public async Task ABatchThatTimedOut_GoesOnRowByRow_SoTheNextTimeoutRepeatsNoGoodRow()
    {
        // Arrange: a busy database times out on row 5, and on row 8 once the batch runs again.
        await using var harness = await ImportRunHarness.CreateAsync(Titles(10), batchSize: 10);
        harness.FailOnce("Row 05", new TimeoutException("The database is busy."));

        // Act
        await harness.RunUntilAFailedRunAsync();
        harness.FailOnce("Row 08", new TimeoutException("The database is busy."));
        await harness.RunUntilAFailedRunAsync();
        var paused = await harness.ProgressAsync();
        await harness.RunAsync();

        // Assert: the progress of the second failure is the one up to the row before it.
        Assert.Equal((7, 7, 7), (paused.ImportedCount, paused.CurrentRow, paused.TotalProcessed));
        Assert.Equal(Titles(10), await harness.SavedAsync());
        Assert.All(Titles(10), title => Assert.InRange(harness.Attempts(title), 1, 2));
        var progress = await harness.ProgressAsync();
        Assert.Equal((10, 10, 10), (progress.ImportedCount, progress.CurrentRow, progress.TotalProcessed));
    }

    // Each of two bad rows in a row is tried once: the first is done when the second one fails.
    [Fact]
    public async Task BadRowsNextToEachOther_AreTriedOnceEach()
    {
        // Arrange
        await using var harness = await ImportRunHarness.CreateAsync(Titles(10), batchSize: 10);
        harness.FailAlways("Row 05", "Row 06", "Row 07", "Row 10");

        // Act
        await harness.RunAsync();

        // Assert
        var progress = await harness.ProgressAsync();
        string[] bad = ["Row 05", "Row 06", "Row 07", "Row 10"];
        Assert.All(bad, title => Assert.Equal(1, harness.Attempts(title)));
        Assert.Equal([5, 6, 7, 10], progress.Errors.Order());
        Assert.Equal(Titles(10).Except(bad), await harness.SavedAsync());
        Assert.All(Titles(10).Except(bad), title => Assert.InRange(harness.Attempts(title), 1, 2));
    }

    // The error of a bad row is saved with a good row before it, and the run may stop in between.
    [Fact]
    public async Task ABadRow_IsNotTriedAgain_WhenARowBeforeItTimesOut()
    {
        // Arrange
        await using var harness = await ImportRunHarness.CreateAsync(Titles(6), batchSize: 6);
        harness.FailAlways("Row 05");
        harness.OnSave = (title, time) =>
        {
            if (title == "Row 03" && time == 2)
            {
                throw new TimeoutException("The database is busy.");
            }
        };

        // Act
        await harness.RunUntilAFailedRunAsync();
        await harness.RunAsync();

        // Assert
        Assert.Equal(1, harness.Attempts("Row 05"));
        Assert.Equal(Titles(6).Except(["Row 05"]), await harness.SavedAsync());
        Assert.Equal([5], (await harness.ProgressAsync()).Errors);
    }

    // The run goes on after the rows that were saved with new filters, which have to know them.
    [Fact]
    public async Task ARowThatRepeatsASavedOne_IsStillSkipped_AfterAnotherRowFailed()
    {
        // Arrange: row 1 comes back in its own batch and in the next one, with two bad rows after it.
        string[] titles = ["Row 01", "Row 02", "Row 03", "Row 04", "Row 01", "Row 06", "Row 07", "Row 01", "Row 09", "Row 10"];
        await using var harness = await ImportRunHarness.CreateAsync(titles, batchSize: 6, services => services
            .AddScoped<IContentImportRowFilter, SkipRepeats>());
        harness.FailAlways("Row 02", "Row 04");

        // Act
        await harness.RunAsync();

        // Assert
        Assert.Equal(["Row 01", "Row 03", "Row 06", "Row 07", "Row 09", "Row 10"], await harness.SavedAsync());
        Assert.Equal([2, 4, 5, 8], (await harness.ProgressAsync()).Errors.Order());
    }

    // The filters see the saved rows of the batch that failed again, not those of the ones before it.
    [Fact]
    public async Task ABadRowInEveryBatch_FiltersEachRowAFewTimesAtMost()
    {
        // Arrange
        var filter = new SkipAllBut(Titles(400));
        await using var harness = await ImportRunHarness.CreateAsync(Titles(400), batchSize: 10, services => services
            .AddSingleton<IContentImportRowFilter>(filter));
        harness.FailAlways([.. Titles(400).Where((_, index) => index % 10 == 5)]);

        // Act
        await harness.RunAsync();

        // Assert
        Assert.Equal(360, (await harness.SavedAsync()).Length);
        Assert.InRange(filter.Rows, 400, 1_600);
        Assert.Equal(1, harness.FileOpened);
    }

    // A filter that stops responding on a row that is saved already would stop each run at the same place.
    [Fact]
    public async Task AFilterThatStoppedOnASavedRow_DoesNotSeeSuchRowsAgain()
    {
        // Arrange: rows 1 to 4 of a failed batch are saved.
        var filter = new SkipAllBut(Titles(10));
        await using var harness = await ImportRunHarness.CreateAsync(
            Titles(10),
            batchSize: 10,
            services => services.AddSingleton<IContentImportRowFilter>(filter),
            part =>
            {
                (part.CurrentRow, part.TotalProcessed, part.ImportedCount) = (4, 4, 4);
                (part.RowByRowFrom, part.RowByRowBatchEnd, part.RowByRowUntil) = (1, 10, 10);
            });

        // Act
        await harness.StopRunOnRowAsync(row: 2, default);
        await harness.RunAsync();

        // Assert
        Assert.Equal(Titles(10).Skip(4), await harness.SavedAsync());
        Assert.Equal(6, filter.Rows);
    }

    // The import is past the rows up to the saved progress, not past the bad rows after it.
    [Fact]
    public void ABadRowThatCanBeReadAgain_IsRemembered_WhenALaterBatchFails()
    {
        // Arrange
        var progress = new ImportFileProcessStatsPart { CurrentRow = 8, RowByRowFrom = 1, RowByRowBatchEnd = 10, RowByRowUntil = 10, RowByRowFailedRows = [5, 9, 10] };

        // Act
        ImportFilesBackgroundTask.GoOnRowByRow(progress, new ImportRowRange(11, 20));

        // Assert
        Assert.Equal([9, 10], progress.RowByRowFailedRows.Order());
    }

    [Fact]
    public async Task ARowSkippedForAStall_IsNotShownToTheFiltersAgain()
    {
        // Arrange: row 5 stopped two runs, and row 8 can't be saved.
        var filter = new SkipAllBut(Titles(10));
        await using var harness = await ImportRunHarness.CreateAsync(Titles(10), batchSize: 10, services => services
            .AddSingleton<IContentImportRowFilter>(filter));
        harness.FailAlways("Row 08");
        await harness.StopRunOnRowAsync(row: 5, new ImportRowRange(1, 10));
        await harness.StopRunOnRowAsync(row: 5, new ImportRowRange(1, 10));

        // Act
        await harness.RunAsync();

        // Assert: nine rows, then the six saved ones again with the last two.
        Assert.Equal(17, filter.Rows);
        Assert.Equal(Titles(10).Except(["Row 05", "Row 08"]), await harness.SavedAsync());
    }

    // Row 1 comes back at the end of its batch, after three bad rows, and one that stopped a run before it was saved.
    [Fact]
    public async Task ARowThatRepeatsASavedOne_IsStillSkipped_HoweverManyRowsFailed()
    {
        // Arrange
        string[] titles = ["Row 01", "Row 02", "Row 03", "Row 04", "Row 05", "Row 06", "Row 07", "Row 08", "Row 01", "Row 10"];
        await using var harness = await ImportRunHarness.CreateAsync(titles, batchSize: 10, services => services
            .AddScoped<IContentImportRowFilter, SkipRepeats>());
        harness.FailAlways("Row 03", "Row 05", "Row 07");

        // Act
        await harness.StopRunOnRowAsync(row: 2, new ImportRowRange(1, 10));
        await harness.RunAsync();

        // Assert
        Assert.Equal(["Row 01", "Row 02", "Row 04", "Row 06", "Row 08", "Row 10"], await harness.SavedAsync());
        Assert.Equal([3, 5, 7, 9], (await harness.ProgressAsync()).Errors.Order());
    }

    // A run stops at its time limit with the rows it has read, which may be some of a batch that failed.
    [Fact]
    public async Task TheTimeLimit_InAFailedBatch_SavesItsRowsOneByOne()
    {
        // Arrange: the clock is read before each row, and the time is up a few rows after the batch failed at row 2.
        var clock = new Mock<IClock>();
        var nowUtc = new DateTime(2026, 11, 2, 9, 0, 0, DateTimeKind.Utc);
        var readsLeft = int.MaxValue;
        clock.Setup(c => c.UtcNow).Returns(() => readsLeft-- == 0 ? nowUtc += TimeSpan.FromDays(1) : nowUtc);
        await using var harness = await ImportRunHarness.CreateAsync(Titles(30), batchSize: 30, services => services.AddSingleton(clock.Object));
        harness.FailAlways("Row 02", "Row 04");
        harness.OnSave = (title, _) => readsLeft = title == "Row 02" ? 15 : readsLeft;

        // Act
        await harness.RunAsync();

        // Assert
        Assert.Equal(-1, Math.Max(readsLeft, -1));
        Assert.Equal(Titles(30).Except(["Row 02", "Row 04"]), await harness.SavedAsync());
        Assert.All(Titles(30), title => Assert.InRange(harness.Attempts(title), 1, 2));
    }

    /// <summary>
    /// Two rows of a batch may name the same item. The last one counts, but when its save fails the earlier one must not be lost.
    /// </summary>
    /// <param name="laterRowFails">Whether the later row can't be saved when its turn comes.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARowThatALaterOneReplaces_IsSaved_WhenTheBatchGoesOnRowByRow(bool laterRowFails)
    {
        // Arrange: rows 5 and 9 name one item, and row 3 fails the batch.
        await using var harness = await ImportRunHarness.CreateAsync(
            [.. Enumerable.Range(1, 10).Select(number => $"Row {number:00},{(number is 5 or 9 ? "item-1" : string.Empty)}")],
            batchSize: 10,
            header: "Title,ContentItemId");
        harness.FailAlways("Row 03");
        harness.OnSave = (title, time) =>
        {
            if (laterRowFails && title == "Row 09" && time > 1)
            {
                throw new InvalidOperationException("'Row 09' can't be saved.");
            }
        };

        // Act
        await harness.RunAsync();

        // Assert
        var expected = Titles(10).Except(laterRowFails ? ["Row 03", "Row 09"] : ["Row 03", "Row 05"]);
        Assert.Equal(expected, await harness.SavedAsync());
        Assert.Equal(laterRowFails ? [3, 9] : [3], (await harness.ProgressAsync()).Errors.Order());
    }

    // Each time rows of a downloaded file of failed rows fail again, their file has one more column with the same name.
    [Fact]
    public async Task AFileWhoseRowsFailedThreeTimes_IsStillImported()
    {
        // Arrange
        await using var harness = await ImportRunHarness.CreateAsync(["Row 01,a,b,c", "Row 02,a,b,c"], batchSize: 5, header: "Title,Errors,Errors,Errors");

        // Act
        await harness.RunAsync();

        // Assert
        Assert.Equal(Titles(2), await harness.SavedAsync());
    }

    // The lead import's row filter leaves its do-not-call decision for the import handler in a service of the scope, by the
    // row. A batch that runs again in another scope without being filtered again would import those rows unmarked.
    [Fact]
    public async Task ABatchThatRunsAgain_IsFilteredAgain_SoWhatAFilterLeavesForAHandlerIsStillThere()
    {
        // Arrange
        var unmarked = new List<string>();
        await using var harness = await ImportRunHarness.CreateAsync(Titles(10), batchSize: 5, services => services
            .AddSingleton(unmarked)
            .AddScoped<RowMarks>()
            .AddScoped<IContentImportRowFilter, MarkingFilter>()
            .AddScoped<ImportRunHarness.IRowMapped, MarkReader>());
        harness.FailAlways("Row 03");

        // Act
        await harness.RunAsync();

        // Assert: row 6 is skipped by the filter, with its reason, whichever batch or row it was read in.
        var progress = await harness.ProgressAsync();
        Assert.Empty(unmarked);
        Assert.Equal(Titles(10).Except(["Row 03", "Row 06"]), await harness.SavedAsync());
        Assert.Equal([3, 6], progress.Errors.Order());
        Assert.Equal("On a list", progress.ErrorMessages[6]);
    }

    private static string[] Titles(int count)
        => [.. Enumerable.Range(1, count).Select(number => $"Row {number:00}")];

    private sealed class SkipAllBut : IContentImportRowFilter
    {
        private readonly string[] _titles;

        public SkipAllBut(string[] titles)
        {
            _titles = titles;
        }

        /// <summary>
        /// Gets how many batches were filtered.
        /// </summary>
        public int Batches { get; private set; }

        /// <summary>
        /// Gets how many times a row was filtered.
        /// </summary>
        public int Rows { get; private set; }

        public Task<bool> InitializeAsync(ContentImportRowFilterInitContext context)
            => Task.FromResult(true);

        public Task PrepareBatchAsync(ContentImportRowFilterBatchContext context)
        {
            Batches++;

            return Task.CompletedTask;
        }

        public Task<bool> ShouldSkipRowAsync(ContentImportRowFilterContext context)
        {
            context.SkipReason = "On a list";
            Rows++;

            return Task.FromResult(!_titles.Contains(context.Row["Title"].ToString()));
        }
    }

    private sealed class SkipRepeats : IContentImportRowFilter
    {
        private readonly HashSet<string> _seen = [];

        public Task<bool> InitializeAsync(ContentImportRowFilterInitContext context)
            => Task.FromResult(true);

        public Task PrepareBatchAsync(ContentImportRowFilterBatchContext context)
            => Task.CompletedTask;

        public Task<bool> ShouldSkipRowAsync(ContentImportRowFilterContext context)
        {
            context.SkipReason = "Repeats an earlier row";

            return Task.FromResult(!_seen.Add(context.Row["Title"].ToString()));
        }
    }

    private sealed class RowMarks
    {
        public HashSet<DataRow> Rows { get; } = [];
    }

    private sealed class MarkingFilter : IContentImportRowFilter
    {
        private readonly RowMarks _marks;

        public MarkingFilter(RowMarks marks)
        {
            _marks = marks;
        }

        public Task<bool> InitializeAsync(ContentImportRowFilterInitContext context)
            => Task.FromResult(true);

        public Task PrepareBatchAsync(ContentImportRowFilterBatchContext context)
            => Task.CompletedTask;

        public Task<bool> ShouldSkipRowAsync(ContentImportRowFilterContext context)
        {
            if (context.Row["Title"].ToString() == "Row 06")
            {
                context.SkipReason = "On a list";

                return Task.FromResult(true);
            }

            _marks.Rows.Add(context.Row);

            return Task.FromResult(false);
        }
    }

    private sealed class MarkReader : ImportRunHarness.IRowMapped
    {
        private readonly RowMarks _marks;
        private readonly List<string> _unmarked;

        public MarkReader(RowMarks marks, List<string> unmarked)
        {
            _marks = marks;
            _unmarked = unmarked;
        }

        public void Mapped(ContentImportContext context)
        {
            if (!_marks.Rows.Contains(context.Row))
            {
                _unmarked.Add(context.Row["Title"].ToString());
            }
        }
    }
}
