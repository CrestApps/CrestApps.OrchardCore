using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.BackgroundTasks;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.ContentTransfer.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Entities;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Modules.ContentTransfer;

/// <summary>
/// Imports that code asks for and waits for, over a real SQLite store.
/// </summary>
public sealed class ContentTransferImporterTests
{
    private static readonly ContentTransferImportRequest _request = new()
    {
        ImportId = "asked-by-code",
        ContentType = ImportRunHarness.ContentType,
        StoredFileName = "import.csv",
        UserId = "uploader",
    };

    [Fact]
    public async Task ImportAsync_ImportsTheFileAndTellsWhichRowsFailed()
    {
        // Arrange
        await using var harness = await CreateAsync();
        harness.FailAlways("B");

        // Act
        var result = await ImportAsync(harness);

        // Assert
        Assert.True(result.IsCompleted);
        Assert.Equal(["A", "C"], await harness.SavedAsync());
        Assert.Equal(2, Assert.Single(result.FailedRows).Key);
    }

    [Fact]
    public async Task ImportAsync_LeavesNoEntryBehindSoTheSameImportCanBeAskedAgain()
    {
        // Arrange
        await using var harness = await CreateAsync();

        // Act
        await ImportAsync(harness);
        var left = await CountAsync(harness);
        var again = await ImportAsync(harness);

        // Assert: only the entry of the harness is there.
        Assert.Equal(1, left);
        Assert.True(again.IsCompleted);
    }

    [Fact]
    public async Task TheBackgroundTask_LeavesAnImportOfCodeAlone()
    {
        // Arrange: the code that asked for the import was stopped before it began.
        await using var harness = await CreateAsync(entry => entry.Put(new DrivenImportPart()));

        // Act
        await harness.InScopeAsync(async services =>
        {
            await ImportFilesBackgroundTask.ProcessEntriesAsync(services, null, TestContext.Current.CancellationToken);

            return true;
        });

        // Assert
        Assert.Empty(await harness.SavedAsync());
        Assert.Equal(ContentTransferEntryStatus.New, (await harness.EntryAsync()).Status);
    }

    private static Task<ImportRunHarness> CreateAsync(Action<ContentTransferEntry> configureEntry = null)
        => ImportRunHarness.CreateAsync(
            ["A", "B", "C"],
            batchSize: 2,
            services => services
                .AddScoped(provider => provider.GetRequiredService<ISession>().Store)
                .AddScoped<IContentTransferImporter, ContentTransferImporter>(),
            configureEntry: configureEntry);

    private static Task<ContentTransferImportResult> ImportAsync(ImportRunHarness harness)
        => harness.InScopeAsync(services => services.GetRequiredService<IContentTransferImporter>().ImportAsync(_request, TestContext.Current.CancellationToken));

    private static Task<int> CountAsync(ImportRunHarness harness)
        => harness.InScopeAsync(services => services.GetRequiredService<ISession>().Query<ContentTransferEntry>().CountAsync(TestContext.Current.CancellationToken));
}
