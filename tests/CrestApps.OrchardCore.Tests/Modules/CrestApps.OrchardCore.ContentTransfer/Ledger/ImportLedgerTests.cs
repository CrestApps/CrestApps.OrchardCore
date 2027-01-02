using System.Data.Common;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Options;
using static CrestApps.OrchardCore.Tests.Modules.ContentTransfer.Ledger.ImportLedgerStoreHarness;

namespace CrestApps.OrchardCore.Tests.Modules.ContentTransfer.Ledger;

/// <summary>
/// The account of an import: one outcome for each outside record, whatever happens to the run.
/// </summary>
public sealed class ImportLedgerTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Record_TheSameRecordTwiceInARun_CountsOnce()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var run = Run("run-1");
        var result = new ImportLedgerResult { Key = Key("user", 7), Outcome = ImportOutcome.Created, Target = new("User", "u7"), SourceHash = "a" };

        // Act
        await harness.RecordAsync(run, result);
        await harness.RecordAsync(run, result);

        // Assert
        var total = Assert.Single(await harness.ReadAsync(ledger => ledger.GetTotalsAsync(run.ItemId, Cancellation)));
        Assert.Equal(1, total.Count);
        Assert.Equal(ImportOutcome.Created, total.Outcome);
    }

    [Fact]
    public async Task Record_TheSameRecordTwiceInABatch_IsRefused()
    {
        // Arrange
        await using var harness = await CreateAsync();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() => harness.RecordAsync(
            Run("run-1"),
            new ImportLedgerResult { Key = Key("user", 7), Outcome = ImportOutcome.Created },
            new ImportLedgerResult { Key = Key("user", 7), Outcome = ImportOutcome.Failed }));
    }

    [Fact]
    public async Task ASecondDocumentForARecord_IsRefusedByTheDatabase()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var run = Run("run-1");
        await harness.RecordAsync(run, new ImportLedgerResult { Key = Key("user", 7), Outcome = ImportOutcome.Created });
        await using var session = harness.Store.CreateSession();

        // Act: what a worker that looked before the first one wrote would save.
        await session.SaveAsync(
            new ImportLedgerEntry { ItemId = "second", SourceSystem = ImportLedgerStoreHarness.System, SourceKind = "user", SourceId = "7", RunId = run.ItemId },
            collection: ImportLedgerConstants.CollectionName,
            cancellationToken: Cancellation);

        // Assert
        await Assert.ThrowsAnyAsync<DbException>(() => session.SaveChangesAsync(Cancellation));
        Assert.Equal(1, (await harness.ReadAsync(ledger => ledger.PageAsync(new ImportLedgerQuery { RunId = run.ItemId }, 0, 10, Cancellation))).Count);
    }

    [Fact]
    public async Task Record_ForAnotherSystemOrWithoutAnId_IsRefused()
    {
        // Arrange
        await using var harness = await CreateAsync();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() => harness.RecordAsync(Run("run-1"), new ImportLedgerResult { Key = new("Moodle/other", "user", "1") }));
        await Assert.ThrowsAsync<ArgumentException>(() => harness.RecordAsync(Run("run-1"), new ImportLedgerResult { Key = new(ImportLedgerStoreHarness.System, "user", null) }));
        await Assert.ThrowsAsync<ArgumentException>(() => harness.RecordAsync(Run("run-1"), new ImportLedgerResult { Key = new(ImportLedgerStoreHarness.System, "user", new string('1', 256)) }));
    }

    [Fact]
    public async Task Record_AFailureAfterASuccess_KeepsWhatWasCarried()
    {
        // Arrange
        await using var harness = await CreateAsync();
        await harness.RecordAsync(Run("run-1"), new ImportLedgerResult { Key = Key("user", 7), Outcome = ImportOutcome.Created, Target = new("User", "u7"), SourceHash = "a", TargetVersion = "1", GroupId = "c1", Label = "Account 7" });

        // Act
        harness.Now = harness.Now.AddDays(1);
        await harness.RecordAsync(Run("run-2"), new ImportLedgerResult { Key = Key("user", 7), Outcome = ImportOutcome.Failed, Reason = new("Timeout", "30") });

        // Assert
        var entry = Assert.Single(await harness.ReadAsync(ledger => ledger.FindAsync([Key("user", 7)], cancellationToken: Cancellation))).Value;
        Assert.Equal(new RecordRef("User", "u7"), entry.Target);
        Assert.Equal("a", entry.SourceHash);
        Assert.Equal("1", entry.TargetVersion);
        Assert.Equal("c1", entry.GroupId);
        Assert.Equal("Account 7", entry.Label);
        Assert.Equal(ImportOutcome.Failed, entry.Outcome);
        Assert.Equal("Timeout", entry.Reason.Code);
        Assert.Equal(["30"], entry.Reason.Values);
        Assert.Equal("run-2", entry.RunId);
        Assert.Equal(harness.Now, entry.ModifiedUtc);
        Assert.Equal(harness.Now.AddDays(-1), entry.CreatedUtc);
    }

    [Fact]
    public async Task DryRun_HasItsOwnRows_AndSeesTheRealOnes()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var real = Run("run-1");
        var dry = Run("dry-1", isDryRun: true);
        await harness.RecordAsync(real, new ImportLedgerResult { Key = Key("user", 1), Outcome = ImportOutcome.Created, Target = new("User", "u1") });
        await harness.RecordAsync(real, new ImportLedgerResult { Key = Key("user", 2), Outcome = ImportOutcome.Created, Target = new("User", "u2") });

        // Act
        await harness.RecordAsync(
            dry,
            new ImportLedgerResult { Key = Key("user", 1), Outcome = ImportOutcome.Unchanged },
            new ImportLedgerResult { Key = Key("user", 3), Outcome = ImportOutcome.Created, Target = new("User", "planned") });
        ExternalRecordKey[] keys = [Key("user", 1), Key("user", 2), Key("user", 3)];
        var seenByDry = await harness.ReadAsync(ledger => ledger.FindAsync(keys, dry, Cancellation));
        var seenByReal = await harness.ReadAsync(ledger => ledger.FindAsync(keys, real, Cancellation));

        // Assert
        Assert.Equal(ImportOutcome.Unchanged, seenByDry[keys[0]].Outcome);
        Assert.Equal("u2", seenByDry[keys[1]].Target.Id);
        Assert.Equal("planned", seenByDry[keys[2]].Target.Id);
        Assert.Equal(2, seenByReal.Count);
        Assert.Equal(ImportOutcome.Created, seenByReal[keys[0]].Outcome);
        Assert.Equal("run-1", seenByReal[keys[0]].RunId);
    }

    [Fact]
    public async Task Find_TellsIdsApartThatDifferOnlyInCase()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var lower = new ExternalRecordKey(ImportLedgerStoreHarness.System, "badge", "aBc");
        var upper = new ExternalRecordKey(ImportLedgerStoreHarness.System, "badge", "ABC");

        // Act
        await harness.RecordAsync(Run("run-1"), new ImportLedgerResult { Key = lower, Target = new("B", "1") }, new ImportLedgerResult { Key = upper, Target = new("B", "2") });
        var found = await harness.ReadAsync(ledger => ledger.FindAsync([lower, upper], cancellationToken: Cancellation));

        // Assert
        Assert.Equal("1", found[lower].Target.Id);
        Assert.Equal("2", found[upper].Target.Id);
    }

    [Fact]
    public async Task Find_MoreKeysThanOneStatementHolds_FindsThemAll()
    {
        // Arrange
        await using var harness = await CreateAsync();
        ImportLedgerResult[] results = [.. Enumerable.Range(1, 450).Select(id => new ImportLedgerResult { Key = Key("user", id), Outcome = ImportOutcome.Created })];
        await harness.RecordAsync(Run("run-1"), results);

        // Act
        var found = await harness.ReadAsync(ledger => ledger.FindAsync([.. results.Select(result => result.Key), Key("user", 451), default], cancellationToken: Cancellation));

        // Assert
        Assert.Equal(450, found.Count);
    }

    [Fact]
    public async Task FindByTarget_ReadsOnlyTheRealRuns()
    {
        // Arrange
        await using var harness = await CreateAsync();
        await harness.RecordAsync(Run("run-1"), new ImportLedgerResult { Key = Key("user", 1), Target = new("User", "u1") }, new ImportLedgerResult { Key = Key("user", 9), Target = new("User", "u1") });
        await harness.RecordAsync(Run("dry-1", isDryRun: true), new ImportLedgerResult { Key = Key("user", 2), Target = new("User", "u1") });

        // Act
        var entries = await harness.ReadAsync(ledger => ledger.FindByTargetAsync(new("User", "u1"), Cancellation));

        // Assert
        Assert.Equal(["1", "9"], entries.Select(entry => entry.SourceId));
    }

    [Fact]
    public async Task Totals_AreCountedByTheDatabase_ByKindOutcomeReasonAndGroup()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var run = Run("run-1");
        await harness.RecordAsync(
            run,
            [
                .. Enumerable.Range(1, 5).Select(id => new ImportLedgerResult { Key = Key("user", id), Outcome = ImportOutcome.Created }),
                .. Enumerable.Range(6, 2).Select(id => new ImportLedgerResult { Key = Key("user", id), Outcome = ImportOutcome.NotCarried, Reason = new("Guest") }),
                new ImportLedgerResult { Key = Key("grade", 1), Outcome = ImportOutcome.Created, GroupId = "c1" },
                new ImportLedgerResult { Key = Key("grade", 2), Outcome = ImportOutcome.Created, GroupId = "c2" },
            ]);
        await harness.RecordAsync(Run("run-2"), new ImportLedgerResult { Key = Key("user", 99), Outcome = ImportOutcome.Created });

        // Act
        var totals = await harness.ReadAsync(ledger => ledger.GetTotalsAsync(run.ItemId, Cancellation));

        // Assert
        Assert.Equal(
            [
                ("grade", ImportOutcome.Created, null, "c1", 1L),
                ("grade", ImportOutcome.Created, null, "c2", 1L),
                ("user", ImportOutcome.Created, null, null, 5L),
                ("user", ImportOutcome.NotCarried, "Guest", null, 2L),
            ],
            totals.Select(total => (total.SourceKind, total.Outcome, total.ReasonCode, total.GroupId, total.Count)));
    }

    [Fact]
    public async Task Page_FiltersAndKeepsTheOrder_WhileTheRunWorks()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var run = Run("run-1");
        await harness.RecordAsync(run, [.. Enumerable.Range(1, 30).Select(id => new ImportLedgerResult { Key = Key("user", id), Outcome = id % 3 == 0 ? ImportOutcome.Failed : ImportOutcome.Created, Reason = id % 3 == 0 ? new("Broken") : null, GroupId = id % 2 == 0 ? "c2" : "c1" })]);

        // A row written again stays where it was.
        await harness.RecordAsync(run, new ImportLedgerResult { Key = Key("user", 1), Outcome = ImportOutcome.Created });

        // Act
        var first = await harness.ReadAsync(ledger => ledger.PageAsync(new ImportLedgerQuery { RunId = run.ItemId }, 0, 3, Cancellation));
        var failed = await harness.ReadAsync(ledger => ledger.PageAsync(new ImportLedgerQuery { RunId = run.ItemId, SourceKind = "user", Outcome = ImportOutcome.Failed, ReasonCode = "Broken", GroupId = "c2" }, 1, 2, Cancellation));

        // Assert
        Assert.Equal(30, first.Count);
        Assert.Equal(["1", "2", "3"], first.Items.Select(entry => entry.SourceId));
        Assert.Equal(5, failed.Count);
        Assert.Equal(["12", "18"], failed.Items.Select(entry => entry.SourceId));
    }

    [Fact]
    public async Task Read_ReturnsEveryRowOnce_OverSeveralBatches()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var run = Run("run-1");
        await harness.RecordAsync(run, [.. Enumerable.Range(1, 1_200).Select(id => new ImportLedgerResult { Key = Key("user", id), Outcome = ImportOutcome.Created })]);
        var ids = new List<string>();

        // Act
        await using (var session = harness.Store.CreateSession())
        {
            await foreach (var entry in harness.Ledger(session).ReadAsync(new ImportLedgerQuery { RunId = run.ItemId }, Cancellation))
            {
                ids.Add(entry.SourceId);
            }
        }

        // Assert
        Assert.Equal(1_200, ids.Count);
        Assert.Equal(1_200, ids.Distinct().Count());
    }

    [Fact]
    public async Task EndedRun_KeepsItsTotals_WhenALaterRunTakesItsRowsOver()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var run = Run("run-1");

        // Act
        await using (var session = harness.Store.CreateSession())
        {
            await harness.Runs(session).CreateAsync(run, Cancellation);
            await harness.Ledger(session).RecordAsync(run, [new ImportLedgerResult { Key = Key("user", 1), Outcome = ImportOutcome.Created }], Cancellation);
            await harness.Runs(session).EndAsync(run, ImportRunStatus.Completed, Cancellation);
            await session.SaveChangesAsync(Cancellation);
        }

        await harness.RecordAsync(Run("run-2"), new ImportLedgerResult { Key = Key("user", 1), Outcome = ImportOutcome.Unchanged });

        // Assert
        await using var later = harness.Store.CreateSession();
        var ended = await harness.Runs(later).FindByIdAsync("run-1", Cancellation);
        Assert.Equal(1, Assert.Single(ended.Totals).Count);
        Assert.Equal(harness.Now, ended.EndedUtc);
        Assert.Empty(await harness.Ledger(later).GetTotalsAsync("run-1", Cancellation));
        Assert.Empty(await harness.Runs(later).GetOpenAsync("Moodle", Cancellation));
    }

    [Fact]
    public async Task Runs_ArePagedNewestFirst_AndOpenOnesAreFound()
    {
        // Arrange
        await using var harness = await CreateAsync();
        await using var session = harness.Store.CreateSession();
        var runs = harness.Runs(session);

        foreach (var (id, status) in new[] { ("a", ImportRunStatus.Completed), ("b", ImportRunStatus.Paused), ("c", ImportRunStatus.Canceled), ("d", ImportRunStatus.Stopped) })
        {
            var run = Run(id);
            run.Status = status;
            run.CreatedUtc = run.CreatedUtc.AddHours(id[0] - 'a');
            await runs.CreateAsync(run, Cancellation);
        }

        await runs.CreateAsync(new ImportRun { ItemId = "other", Importer = "Other" }, Cancellation);

        // Act
        var page = await runs.PageByImporterAsync("Moodle", 1, 2, Cancellation);
        var open = await runs.GetOpenAsync("Moodle", Cancellation);

        // Assert
        Assert.Equal(4, page.Count);
        Assert.Equal(["c", "b"], page.Items.Select(run => run.ItemId));
        Assert.Equal(["b", "d"], open.Select(run => run.ItemId));
    }

    [Fact]
    public async Task Retention_DeletesOldDryRunRows_AndNoRealOnes()
    {
        // Arrange
        await using var harness = await CreateAsync();
        await harness.RecordAsync(Run("run-1"), new ImportLedgerResult { Key = Key("user", 1) });
        await harness.RecordAsync(Run("dry-1", isDryRun: true), new ImportLedgerResult { Key = Key("user", 1) });
        harness.Now = harness.Now.AddDays(20);
        await harness.RecordAsync(Run("dry-2", isDryRun: true), new ImportLedgerResult { Key = Key("user", 1) });
        await using var session = harness.Store.CreateSession();
        var policy = new ImportLedgerRetentionPolicy(session, Options.Create(new ImportLedgerOptions()));

        // Act
        Assert.True(policy.TryGetCutoff(harness.Now.AddDays(11), out var cutoff));
        var purged = await policy.PurgeBatchAsync(cutoff, 100, Cancellation);
        await session.SaveChangesAsync(Cancellation);

        // Assert
        Assert.Equal(1, purged);
        Assert.Empty(await harness.ReadAsync(ledger => ledger.GetTotalsAsync("dry-1", Cancellation)));
        Assert.Single(await harness.ReadAsync(ledger => ledger.GetTotalsAsync("dry-2", Cancellation)));
        Assert.Single(await harness.ReadAsync(ledger => ledger.GetTotalsAsync("run-1", Cancellation)));
    }

    [Fact]
    public void Retention_OfZeroDays_KeepsDryRuns()
    {
        // Arrange
        var policy = new ImportLedgerRetentionPolicy(null, Options.Create(new ImportLedgerOptions { DryRunRetentionDays = 0 }));

        // Act & Assert
        Assert.False(policy.TryGetCutoff(new DateTime(2027, 1, 1), out _));
    }

    [Fact]
    public async Task Forgetting_EmptiesWhatNamesThePerson_AndKeepsTheRecords()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var run = Run("run-1");
        await harness.RecordAsync(
            run,
            new ImportLedgerResult { Key = Key("user", 7), PersonId = "7", Label = "Ada", Outcome = ImportOutcome.Conflict, Reason = new("Email", "ada@example.com", "a@example.com") },
            new ImportLedgerResult { Key = Key("grade", 1), PersonId = "7", Label = "Ada: Quiz", Outcome = ImportOutcome.Created },
            new ImportLedgerResult { Key = Key("user", 8), PersonId = "8", Label = "Bruno", Outcome = ImportOutcome.Created });

        // Act
        var forgotten = await harness.ChangeAsync(ledger => ledger.ForgetPersonAsync(ImportLedgerStoreHarness.System, "7", Cancellation));
        var another = await harness.ChangeAsync(ledger => ledger.ForgetPersonAsync("Moodle/other", "8", Cancellation));

        // Assert
        Assert.Equal(2, forgotten.Count);
        Assert.Empty(another);
        Assert.All(forgotten, entry => Assert.Null(entry.Label));
        Assert.Equal(["", ""], forgotten[0].Reason.Values);
        Assert.Equal("Email", forgotten[0].Reason.Code);
        Assert.Equal(["Bruno"], (await harness.ReadAsync(ledger => ledger.PageAsync(new ImportLedgerQuery { RunId = run.ItemId }, 0, 10, Cancellation))).Items.Select(entry => entry.Label).Where(label => label is not null));
    }

    [Fact]
    public async Task Totals_AreAnsweredFromAnIndexAlone()
    {
        // Arrange
        await using var harness = await CreateAsync();
        await using var session = harness.Store.CreateSession();
        var transaction = await session.BeginTransactionAsync(Cancellation);
        await using var command = transaction.Connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "EXPLAIN QUERY PLAN " + ImportLedgerQueries.BuildTotalsSql(harness.Store.Configuration);
        var parameter = command.CreateParameter();
        parameter.ParameterName = ImportLedgerQueries.RunIdParameter;
        parameter.Value = "run-1";
        command.Parameters.Add(parameter);

        // Act
        var plan = new List<string>();

        await using (var reader = await command.ExecuteReaderAsync(Cancellation))
        {
            while (await reader.ReadAsync(Cancellation))
            {
                plan.Add(reader.GetString(reader.FieldCount - 1));
            }
        }

        // Assert
        Assert.Contains(plan, line => line.Contains("COVERING INDEX", StringComparison.Ordinal) && line.Contains("IDX_ImportLedgerEntryIndex_Totals", StringComparison.Ordinal));
        Assert.DoesNotContain(plan, line => line.Contains("TEMP B-TREE", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ReadMissing_GivesWhatEarlierRunsBrought_AndTheOtherSystemHasNoMore()
    {
        // Arrange
        await using var harness = await CreateAsync();
        await harness.RecordAsync(Run("run-1"), Carried("user", 1), Carried("user", 2), Carried("user", 3), Carried("course", 4), new ImportLedgerResult { Key = Key("user", 5), Outcome = ImportOutcome.NotCarried });
        await harness.RecordAsync(Run("run-2"), Carried("user", 1));
        await harness.RecordAsync(Run("dry-run", isDryRun: true), Carried("user", 6));

        // Act
        var missing = await ReadAsync("run-2", "1", "2");
        var inADryRun = await ReadAsync("dry-run", "2", "3");

        // Assert: what was never brought, another kind, and what a dry run only planned are not missing.
        Assert.Equal(["3"], missing);
        Assert.Equal(["1"], inADryRun);

        Task<List<string>> ReadAsync(string runId, params string[] present)
            => harness.ReadAsync(ledger => ledger.ReadMissingAsync(ImportLedgerStoreHarness.System, "user", runId, present.ToAsyncEnumerable(), Cancellation).Select(entry => entry.SourceId).ToListAsync(Cancellation).AsTask());

        static ImportLedgerResult Carried(string kind, int id)
            => new() { Key = Key(kind, id), Outcome = ImportOutcome.Created, Target = new("Record", $"{kind}{id}") };
    }

    [Fact]
    public async Task FindByAlias_FindsTheRecordTheOtherNameStandsFor()
    {
        // Arrange
        await using var harness = await CreateAsync();
        await harness.RecordAsync(Run("run-1"), Named(1, "context:57", "quiz:3"), Named(2, "context:58"));
        await harness.RecordAsync(Run("dry-run", isDryRun: true), Named(3, "context:59"));

        // Act: a later run that gives no names keeps them, and one that gives others replaces them.
        await harness.RecordAsync(Run("run-2"), Named(1), Named(2, "context:60"));

        // Assert
        Assert.Equal("1", await FindAsync("context:57"));
        Assert.Equal("1", await FindAsync("quiz:3"));
        Assert.Equal("2", await FindAsync("context:60"));
        Assert.Null(await FindAsync("context:58"));
        Assert.Null(await FindAsync("context:59"));
        Assert.Null(await FindAsync("context:57", "Moodle/other"));
        Assert.Null(await FindAsync(null));

        Task<string> FindAsync(string alias, string system = ImportLedgerStoreHarness.System)
            => harness.ReadAsync(async ledger => (await ledger.FindByAliasAsync(system, alias, Cancellation))?.SourceId);

        static ImportLedgerResult Named(int id, params string[] aliases)
            => new() { Key = Key("course_modules", id), Outcome = ImportOutcome.Created, Target = new("Record", $"{id}"), Aliases = aliases };
    }
}
