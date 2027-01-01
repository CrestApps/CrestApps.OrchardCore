using System.Data.Common;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging.Abstractions;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Utilities;

/// <summary>
/// Runs a resumable step the way a tenant does, and reads or damages the stored records it visits, for tests that stop a
/// step part way, run it twice or give it a record it can't read.
/// </summary>
internal static class ResumableStepKit
{
    /// <summary>
    /// Runs one pass of the pending steps on a new <see cref="ResumableSteps"/>, so nothing but the stored document is
    /// carried over from the pass before, as after a restart.
    /// </summary>
    /// <param name="document">The stored document of the pending steps.</param>
    /// <param name="step">The step.</param>
    /// <returns>Whether the step is still pending.</returns>
    public static async Task<bool> PassAsync(ResumableStepsDocument document, IResumableStep step)
    {
        await CheckoutMigrationTestHelper.Steps(document).RunPendingAsync([step], NullLogger.Instance, TestContext.Current.CancellationToken);

        return document.Pending.ContainsKey(step.Name);
    }

    /// <summary>
    /// Asks for a step and runs passes until it is done.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <param name="data">The data the step is asked with.</param>
    /// <returns>How many passes it took.</returns>
    public static async Task<int> RunToEndAsync(IResumableStep step, IReadOnlyDictionary<string, string> data = null)
    {
        var document = new ResumableStepsDocument();

        await CheckoutMigrationTestHelper.Steps(document).RequestAsync(step.Name, data);

        for (var passes = 1; passes <= 50; passes++)
        {
            if (!await PassAsync(document, step))
            {
                return passes;
            }
        }

        throw new InvalidOperationException($"The step '{step.Name}' never ends.");
    }

    /// <summary>
    /// Returns every stored document of a collection with its version and content, to see that nothing was written.
    /// </summary>
    public static async Task<IReadOnlyList<string>> SnapshotAsync(IStore store, string collection)
    {
        await using var session = store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await using var command = Command(transaction, $"SELECT {Column(store, "Id")}, {Column(store, "Version")}, {Column(store, "Content")} FROM {DocumentTable(store, collection)} ORDER BY {Column(store, "Id")}");
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var documents = new List<string>();

        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            documents.Add($"{reader.GetValue(0)} v{reader.GetValue(1)} {reader.GetValue(2)}");
        }

        return documents;
    }

    /// <summary>
    /// Replaces the stored content of one record with text that is no JSON, so reading the record throws.
    /// </summary>
    public static async Task CorruptAsync<TIndex>(IStore store, string collection, string itemId)
    {
        await ExecuteAsync(
            store,
            $"UPDATE {DocumentTable(store, collection)} SET {Column(store, "Content")} = '{{' WHERE {Column(store, "Id")} = (SELECT {Column(store, "DocumentId")} FROM {IndexTable<TIndex>(store, collection)} WHERE {Column(store, "ItemId")} = @itemId)",
            itemId);
    }

    /// <summary>
    /// Empties a column of an index, as it is for the records saved before the column was added; of one record when an id
    /// is given.
    /// </summary>
    public static async Task ClearAsync<TIndex>(IStore store, string collection, string column, string itemId = null)
    {
        await ExecuteAsync(
            store,
            $"UPDATE {IndexTable<TIndex>(store, collection)} SET {Column(store, column)} = NULL WHERE @itemId IS NULL OR {Column(store, "ItemId")} = @itemId",
            itemId);
    }

    private static async Task ExecuteAsync(IStore store, string sql, string itemId)
    {
        await using var session = store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await using var command = Command(transaction, sql);
        var parameter = command.CreateParameter();

        parameter.ParameterName = "@itemId";
        parameter.Value = (object)itemId ?? DBNull.Value;
        command.Parameters.Add(parameter);

        Assert.True(await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken) > 0);
        await transaction.CommitAsync(TestContext.Current.CancellationToken);
    }

    private static DbCommand Command(DbTransaction transaction, string sql)
    {
        var command = transaction.Connection.CreateCommand();

        command.Transaction = transaction;
        command.CommandText = sql;

        return command;
    }

    private static string Column(IStore store, string name)
        => store.Configuration.SqlDialect.QuoteForColumnName(name);

    private static string DocumentTable(IStore store, string collection)
        => store.Configuration.SqlDialect.QuoteForTableName(store.Configuration.TableNameConvention.GetDocumentTable(collection), store.Configuration.Schema);

    private static string IndexTable<TIndex>(IStore store, string collection)
        => store.Configuration.SqlDialect.QuoteForTableName(store.Configuration.TableNameConvention.GetIndexTable(typeof(TIndex), collection), store.Configuration.Schema);
}
